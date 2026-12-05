using NUnit.Framework;
using PTZPadController.DataAccessLayer;
using System;
using System.Linq;

namespace UnitTestPTZPadController.DataAccessLayer
{
    public class ViscaFrameReaderUnitTest
    {
        private static readonly byte[] Ack = { 0x00, 0x05, 0x90, 0x41, 0xFF };
        private static readonly byte[] Completion = { 0x00, 0x05, 0x90, 0x51, 0xFF };
        private static readonly byte[] Zoom = { 0x00, 0x09, 0x90, 0x50, 0x01, 0x02, 0x03, 0x04, 0xFF };

        private static string[] Read(ViscaFrameReader reader, params byte[][] reads) =>
            reads.SelectMany(r => reader.Append(r, r.Length)).Select(f => BitConverter.ToString(f)).ToArray();

        [Test]
        public void OneFramePerRead()
        {
            var reader = new ViscaFrameReader();
            CollectionAssert.AreEqual(new[] { BitConverter.ToString(Ack), BitConverter.ToString(Completion) }, Read(reader, Ack, Completion));
            Assert.AreEqual(0, reader.PendingCount);
        }

        [Test]
        public void SeveralFramesInOneReadAreAllGiven()
        {
            // The camera answers ACK, completion and inquiry quickly: TCP gives them in one read.
            var reader = new ViscaFrameReader();
            var read = Ack.Concat(Completion).Concat(Zoom).ToArray();

            CollectionAssert.AreEqual(new[] { BitConverter.ToString(Ack), BitConverter.ToString(Completion), BitConverter.ToString(Zoom) }, Read(reader, read));
        }

        [Test]
        public void FrameSplitOverTwoReadsIsGivenWhenComplete()
        {
            var reader = new ViscaFrameReader();

            CollectionAssert.IsEmpty(Read(reader, Zoom.Take(4).ToArray()));
            Assert.AreEqual(4, reader.PendingCount);
            CollectionAssert.AreEqual(new[] { BitConverter.ToString(Zoom) }, Read(reader, Zoom.Skip(4).ToArray()));
            Assert.AreEqual(0, reader.PendingCount);
        }

        [Test]
        public void FrameStartSplitAfterTheZeroIsKept()
        {
            var reader = new ViscaFrameReader();
            var first = Ack.Concat(new byte[] { 0x00 }).ToArray();

            CollectionAssert.AreEqual(new[] { BitConverter.ToString(Ack) }, Read(reader, first));
            CollectionAssert.AreEqual(new[] { BitConverter.ToString(Completion) }, Read(reader, Completion.Skip(1).ToArray()));
        }

        [Test]
        public void NoiseBeforeAFrameIsDropped()
        {
            var reader = new ViscaFrameReader();
            var read = new byte[] { 0xFF, 0x12, 0x00, 0x00 }.Concat(Ack).ToArray();

            CollectionAssert.AreEqual(new[] { BitConverter.ToString(Ack) }, Read(reader, read));
        }

        [Test]
        public void EndlessNoiseDoesNotGrowTheBuffer()
        {
            var reader = new ViscaFrameReader();
            var start = new byte[] { 0x00, 0xFF };   // a frame of 255 bytes that never ends
            reader.Append(start, start.Length);
            var noise = Enumerable.Repeat((byte)0x01, ViscaFrameReader.MaxPendingBytes).ToArray();

            reader.Append(noise, noise.Length);

            Assert.That(reader.PendingCount, Is.LessThanOrEqualTo(ViscaFrameReader.MaxPendingBytes));
        }
    }
}
