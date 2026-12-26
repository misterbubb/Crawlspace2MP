using System;
using System.Collections.Generic;

namespace Crawlspace2MP
{
    /// <summary>
    /// Splits messages to fit Epic's packet limit and puts them back together. A small message costs one extra
    /// byte. Larger ones are cut into numbered pieces; when a piece of an unreliable message is lost, the whole
    /// message is dropped and its space is reused.
    /// </summary>
    internal sealed class EosPackets
    {
        public const int MaxPacket = 1170;
        public const int MaxMessage = 256 * 1024;
        private const byte Whole = 0, Piece = 1;
        private const int PieceHeader = 7;
        private const int PieceData = MaxPacket - PieceHeader;
        private const int MaxPartials = 4;

        private readonly byte[] _buffer = new byte[MaxPacket];
        private ushort _nextId;

        private sealed class Partial
        {
            public ushort Id;
            public byte[] Data;
            public bool[] Have;
            public int Missing, Length;
        }
        private readonly Dictionary<string, List<Partial>> _partials = new Dictionary<string, List<Partial>>();

        /// <summary>Calls send once per packet. The segment is only valid during the call. Stops at the first failure.</summary>
        public bool Split(byte[] message, Func<ArraySegment<byte>, bool> send)
        {
            if (message.Length > MaxMessage) return false;
            if (message.Length < MaxPacket)
            {
                _buffer[0] = Whole;
                Buffer.BlockCopy(message, 0, _buffer, 1, message.Length);
                return send(new ArraySegment<byte>(_buffer, 0, message.Length + 1));
            }
            int count = (message.Length + PieceData - 1) / PieceData;
            ushort id = _nextId++;
            for (int i = 0; i < count; i++)
            {
                int offset = i * PieceData, length = Math.Min(PieceData, message.Length - offset);
                _buffer[0] = Piece;
                Put(1, id); Put(3, (ushort)i); Put(5, (ushort)count);
                Buffer.BlockCopy(message, offset, _buffer, PieceHeader, length);
                if (!send(new ArraySegment<byte>(_buffer, 0, PieceHeader + length))) return false;
            }
            return true;
        }

        /// <summary>Returns a complete message, or null while pieces are missing or when the packet is not valid.</summary>
        public byte[] Receive(string user, byte channel, byte[] packet)
        {
            if (packet.Length < 1) return null;
            if (packet[0] == Whole)
            {
                var message = new byte[packet.Length - 1];
                Buffer.BlockCopy(packet, 1, message, 0, message.Length);
                return message;
            }
            if (packet[0] != Piece || packet.Length <= PieceHeader) return null;

            ushort id = Get(packet, 1);
            int index = Get(packet, 3), count = Get(packet, 5), length = packet.Length - PieceHeader;
            if (count < 2 || index >= count || length > PieceData || (index < count - 1 && length != PieceData)
                || (count - 1) * PieceData >= MaxMessage) return null;

            string key = user + "/" + channel;
            if (!_partials.TryGetValue(key, out var list)) _partials[key] = list = new List<Partial>();
            Partial p = list.Find(x => x.Id == id);
            if (p != null && p.Have.Length != count) { list.Remove(p); p = null; }
            if (p == null)
            {
                if (list.Count >= MaxPartials) list.RemoveAt(0);
                list.Add(p = new Partial { Id = id, Data = new byte[count * PieceData], Have = new bool[count], Missing = count });
            }
            if (p.Have[index]) return null;
            p.Have[index] = true;
            p.Missing--;
            Buffer.BlockCopy(packet, PieceHeader, p.Data, index * PieceData, length);
            if (index == count - 1) p.Length = index * PieceData + length;
            if (p.Missing > 0) return null;

            list.Remove(p);
            Array.Resize(ref p.Data, p.Length);
            return p.Data;
        }

        public void Forget(string user)
        {
            foreach (string key in new List<string>(_partials.Keys))
                if (key.StartsWith(user + "/", StringComparison.Ordinal)) _partials.Remove(key);
        }

        private void Put(int at, ushort value) { _buffer[at] = (byte)value; _buffer[at + 1] = (byte)(value >> 8); }
        private static ushort Get(byte[] b, int at) => (ushort)(b[at] | b[at + 1] << 8);
    }
}
