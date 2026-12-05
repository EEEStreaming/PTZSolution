using System;
using System.Collections.Generic;

namespace PTZPadController.DataAccessLayer
{
    /// <summary>
    /// Cuts the bytes received from a camera into framed messages "00 LL ..." (LL: length of the whole frame).
    /// A network read may hold several frames, or a part of one: the rest is kept for the next read.
    /// </summary>
    public class ViscaFrameReader
    {
        /// <summary>Bytes kept at most while waiting for the end of a frame.</summary>
        public const int MaxPendingBytes = 4096;

        private readonly List<byte> m_Pending = new List<byte>();

        /// <summary>Bytes waiting for the end of their frame.</summary>
        public int PendingCount => m_Pending.Count;

        /// <summary>Adds the bytes of a read and returns the frames now complete, in order.</summary>
        public List<byte[]> Append(byte[] data, int count)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));
            if (count < 0 || count > data.Length)
                throw new ArgumentOutOfRangeException(nameof(count));

            for (int i = 0; i < count; i++)
                m_Pending.Add(data[i]);

            var frames = new List<byte[]>();
            while (true)
            {
                // Start of a frame: 00 followed by a length (not 00).
                int start = 0;
                while (start < m_Pending.Count - 1 && !(m_Pending[start] == 0x00 && m_Pending[start + 1] >= 2))
                    start++;
                if (start > 0)
                {
                    // Bytes before a frame: noise, dropped. Keep a last 00 that may start the next frame.
                    m_Pending.RemoveRange(0, start);
                }
                if (m_Pending.Count < 2)
                    break;
                if (m_Pending[0] != 0x00 || m_Pending[1] < 2)
                {
                    // Only a single byte that cannot start a frame is left.
                    m_Pending.RemoveAt(0);
                    continue;
                }
                int length = m_Pending[1];
                if (m_Pending.Count < length)
                    break;   // the end of the frame comes with the next read
                frames.Add(m_Pending.GetRange(0, length).ToArray());
                m_Pending.RemoveRange(0, length);
            }

            if (m_Pending.Count > MaxPendingBytes)
            {
                PTZLogger.Log.Error("ViscaFrameReader, {0} bytes without a complete frame: cleared", m_Pending.Count);
                m_Pending.Clear();
            }
            return frames;
        }

        public void Clear() => m_Pending.Clear();
    }
}
