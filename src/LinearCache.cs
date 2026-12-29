using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;

namespace R6Vegas2KoreanPatcher
{
    // Linear\*.lin: 게임이 시작할 때 미리 읽는 파일 묶음(빅 엔디언).
    // u32 쌍 개수, (푼 위치, 압축 위치) 쌍, 64 KiB 단위 zlib 조각, 32 KiB 경계까지 0.
    internal static class LinearCache
    {
        private const int Chunk = 65536, Alignment = 32768;

        internal static byte[] Decompress(byte[] data)
        {
            int count = (int)Big(data, 0), start = 4 + count * 8;
            Storage.Require(count > 1 && start < data.Length, "시작 캐시의 형식이 다릅니다.");
            var result = new byte[Big(data, 4 + (count - 1) * 8)];
            for (int i = 0; i + 1 < count; i++)
            {
                int raw = (int)Big(data, 4 + i * 8), packed = (int)Big(data, 8 + i * 8), nextRaw = (int)Big(data, 12 + i * 8), nextPacked = (int)Big(data, 16 + i * 8);
                if (packed == nextPacked) continue;
                Storage.Require(nextPacked > packed && nextRaw > raw && start + nextPacked <= data.Length && nextRaw <= result.Length, "시작 캐시의 형식이 다릅니다.");
                Inflate(data, start + packed, nextPacked - packed, result, raw, nextRaw - raw);
            }
            return result;
        }

        // 한 구간에 zlib 조각이 여러 개 이어질 수 있다(헤더 부분).
        private static void Inflate(byte[] data, int at, int length, byte[] result, int offset, int size)
        {
            int end = at + length, done = 0;
            while (done < size)
            {
                Storage.Require(at + 6 < end, "시작 캐시 압축이 잘못되었습니다.");
                // 한 바이트씩 넘겨야 조각이 끝난 위치를 정확히 알 수 있다. 조각이 하나뿐인 구간은 한 번에 읽는다.
                var input = new SliceStream(data, at + 2, end, size > Chunk);
                using (var inflater = new DeflateStream(input, CompressionMode.Decompress))
                {
                    int read;
                    while (done < size && (read = inflater.Read(result, offset + done, size - done)) > 0) done += read;
                    // 조각의 끝 표시까지 읽는다
                    if (done == size) Storage.Require(inflater.Read(new byte[1], 0, 1) == 0, "시작 캐시 압축이 잘못되었습니다.");
                }
                at = input.Next + 4;
            }
        }

        internal static byte[] Compress(byte[] raw, int headerSize)
        {
            var starts = new List<int>();
            for (int i = 0; i < headerSize; i += Chunk) starts.Add(i);
            int heads = starts.Count;
            for (int i = headerSize; i < raw.Length; i += Chunk) starts.Add(i);
            var packed = new byte[starts.Count][];
            Parallel.For(0, starts.Count, i =>
            {
                int end = i + 1 < starts.Count ? starts[i + 1] : raw.Length;
                packed[i] = Deflate(raw, starts[i], end - starts[i]);
            });
            using (var output = new MemoryStream(raw.Length / 2))
            {
                PutBig(output, (uint)starts.Count + 1);
                uint at = 0;
                for (int i = 0; i < starts.Count; i++)
                {
                    // 헤더 조각은 모두 (0, 0)으로 적는다
                    PutBig(output, i < heads ? 0 : (uint)starts[i]); PutBig(output, i < heads ? 0 : at);
                    at += (uint)packed[i].Length;
                }
                PutBig(output, (uint)raw.Length); PutBig(output, at);
                foreach (var chunk in packed) output.Write(chunk, 0, chunk.Length);
                int rest = (int)(output.Length % Alignment);
                if (rest > 0) output.Write(new byte[Alignment - rest], 0, Alignment - rest);
                return output.ToArray();
            }
        }

        private static byte[] Deflate(byte[] raw, int offset, int count)
        {
            using (var output = new MemoryStream())
            {
                output.WriteByte(0x78); output.WriteByte(0xDA);
                using (var deflater = new DeflateStream(output, CompressionLevel.Optimal, true)) deflater.Write(raw, offset, count);
                // 베가스 2의 압축 조각은 마지막 네 바이트가 0이다.
                PutBig(output, 0);
                return output.ToArray();
            }
        }

        private static uint Big(byte[] b, int at)
        {
            Storage.Require(at >= 0 && at + 4 <= b.Length, "시작 캐시의 형식이 다릅니다.");
            return (uint)(b[at] << 24 | b[at + 1] << 16 | b[at + 2] << 8 | b[at + 3]);
        }
        private static void PutBig(Stream s, uint v) { s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }

        private sealed class SliceStream : Stream
        {
            private readonly byte[] data; private readonly int end; private readonly bool single;
            public int Next;
            public SliceStream(byte[] data, int start, int end, bool single) { this.data = data; Next = start; this.end = end; this.single = single; }
            public override int Read(byte[] buffer, int offset, int count)
            {
                int n = Math.Min(single ? 1 : count, end - Next);
                if (n <= 0) return 0;
                Buffer.BlockCopy(data, Next, buffer, offset, n); Next += n; return n;
            }
            public override bool CanRead { get { return true; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { throw new NotSupportedException(); } }
            public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
            public override void SetLength(long value) { throw new NotSupportedException(); }
            public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        }
    }
}
