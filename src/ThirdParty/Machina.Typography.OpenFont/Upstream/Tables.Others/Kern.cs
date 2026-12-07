//Apache2, 2017-present, WinterDev
//Apache2, 2014-2016, Samuel Carlsson, WinterDev

using System;
using System.Collections.Generic;
using System.IO;

namespace Typography.OpenFont.Tables
{
    sealed class Kern : TableEntry
    {
        public const string _N = "kern";
        public override string Name => _N;

        private const int TableHeaderBytes = 4;
        private const int SubtableHeaderBytes = 6;
        private const int Format0HeaderBytes = 8;
        private const int PairBytes = 6;
        private const int Horizontal = 1;
        private const int Minimum = 2;
        private const int CrossStream = 4;
        private const int Override = 8;

        private readonly Dictionary<uint, int> _adjustments = new Dictionary<uint, int>();

        public short GetKerningDistance(ushort left, ushort right)
        {
            if (!_adjustments.TryGetValue(PairKey(left, right), out int adjustment))
            {
                return 0;
            }

            // The public API returns a signed 16-bit distance.
            return (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, adjustment));
        }

        protected override void ReadContentFrom(BinaryReader reader)
        {
            if (TableLength < TableHeaderBytes)
            {
                throw new InvalidDataException("Incomplete kern table header.");
            }

            long tableEnd = reader.BaseStream.Position + TableLength;
            ushort version = reader.ReadUInt16();
            if (version != 0)
            {
                // Apple's extended kern table uses a different header and formats.
                return;
            }

            ushort subtableCount = reader.ReadUInt16();
            for (int i = 0; i < subtableCount; i++)
            {
                long start = reader.BaseStream.Position;
                if (tableEnd - start < SubtableHeaderBytes)
                {
                    throw new InvalidDataException("Incomplete kern subtable header.");
                }

                ushort subtableVersion = reader.ReadUInt16();
                ushort length = reader.ReadUInt16();
                ushort coverage = reader.ReadUInt16();
                int format = coverage >> 8;
                long end = start + length;
                if (subtableCount == 1 && format == 0 && tableEnd - start > ushort.MaxValue)
                {
                    // Large Windows fonts such as Calibri wrap the 16-bit subtable length.
                    // The sfnt directory still bounds the single subtable.
                    end = tableEnd;
                }
                if (end - start < SubtableHeaderBytes || end > tableEnd)
                {
                    throw new InvalidDataException("Invalid kern subtable length.");
                }

                int adjustmentKind = coverage & (Horizontal | Minimum | CrossStream);
                if (subtableVersion == 0 && format == 0 && adjustmentKind == Horizontal)
                {
                    ReadFormat0(reader, end, (coverage & Override) != 0);
                }

                reader.BaseStream.Position = end;
            }
        }

        private void ReadFormat0(BinaryReader reader, long end, bool replace)
        {
            long remainingBytes = end - reader.BaseStream.Position;
            if (remainingBytes < Format0HeaderBytes)
            {
                throw new InvalidDataException("Incomplete kern format 0 header.");
            }

            ushort pairCount = reader.ReadUInt16();
            reader.ReadUInt16(); // searchRange
            reader.ReadUInt16(); // entrySelector
            reader.ReadUInt16(); // rangeShift
            if (pairCount * PairBytes > remainingBytes - Format0HeaderBytes)
            {
                throw new InvalidDataException("Kern format 0 pairs exceed the subtable length.");
            }

            for (int i = 0; i < pairCount; i++)
            {
                uint key = PairKey(reader.ReadUInt16(), reader.ReadUInt16());
                int adjustment = reader.ReadInt16();
                if (!replace && _adjustments.TryGetValue(key, out int previous))
                {
                    adjustment += previous;
                }

                _adjustments[key] = adjustment;
            }
        }

        private static uint PairKey(ushort left, ushort right) => ((uint)left << 16) | right;
    }
}
