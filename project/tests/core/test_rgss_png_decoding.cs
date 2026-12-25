using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using Godot;
using UniversalRPG.Rgss;
using UniversalRPG.Rm2k.Rendering;

namespace UniversalRPG.Tests.Core;

public partial class TestRgssBitmapFiles : UniversalRPG.Tests.Framework.TestBase
{
    public void Test_RgbAndRgbaFiltersMatchNativePngDecoding()
    {
        foreach (var channels in new[] { 3, 4 })
        foreach (var filter in new[] { 0, 1, 2, 3, 4 })
        {
            var raw = Enumerable.Range(0, 3 * 2 * channels).Select(i => (byte)(i * 19 + 7)).ToArray();
            var rows = new byte[2 * (3 * channels + 1)];
            for (var y = 0; y < 2; y++)
            {
                rows[y * (3 * channels + 1)] = (byte)filter;
                for (var x = 0; x < 3 * channels; x++)
                {
                    var index = y * 3 * channels + x;
                    int a = x >= channels ? raw[index - channels] : 0;
                    int b = y > 0 ? raw[index - 3 * channels] : 0;
                    int c = y > 0 && x >= channels ? raw[index - 4 * channels] : 0;
                    var prediction = filter switch
                    {
                        0 => 0, 1 => a, 2 => b, 3 => (a + b) / 2,
                        _ => PngPaeth(a, b, c),
                    };
                    rows[y * (3 * channels + 1) + 1 + x] = unchecked((byte)(raw[index] - prediction));
                }
            }
            var png = Png(3, 2, channels == 4 ? 6 : 2, 8, rows);
            var parsed = new RgssPngImage(png, CancellationToken.None);
            var pixels = new Rm2kPixelBuffer(3, 2);
            parsed.DecodeInto(pixels, CancellationToken.None);
            using var native = new Image();
            AssertEq(native.LoadPngFromBuffer(png), Error.Ok);
            native.Convert(Image.Format.Rgba8);
            AssertTrue(pixels.Pixels.SequenceEqual(native.GetData()), $"Native PNG oracle: channels={channels}, filter={filter}");
            for (var i = 0; i < 6; i++)
                AssertEq(pixels.Pixels[i * 4], raw[i * channels], "RGB expansion must not overwrite later source pixels.");
        }
    }

    public void Test_IndexedDepthsAndTransparencyMatchNativePixelsWithoutRm2kColorKey()
    {
        foreach (var depth in new[] { 1, 2, 4, 8 })
        foreach (var transparent in new[] { false, true })
        {
            byte packed = depth switch { 1 => 64, 2 => 16, 4 => 1, _ => 0 };
            var rows = depth == 8 ? new byte[] { 0, 0, 1 } : new byte[] { 0, packed };
            var png = Png(2, 1, 3, depth, rows, new byte[] { 19, 23, 29, 31, 37, 41 },
                transparent ? new byte[] { 255, 87 } : null);
            var pixels = new Rm2kPixelBuffer(2, 1);
            new RgssPngImage(png, CancellationToken.None).DecodeInto(pixels, CancellationToken.None);
            AssertEq(pixels.Pixels[3], (byte)255, "Palette index zero is opaque unless tRNS says otherwise.");
            AssertEq(pixels.Pixels[7], transparent ? (byte)87 : (byte)255);
            using var native = new Image();
            AssertEq(native.LoadPngFromBuffer(png), Error.Ok);
            native.Convert(Image.Format.Rgba8);
            AssertTrue(pixels.Pixels.SequenceEqual(native.GetData()));
        }
        var keyed = Png(2, 1, 2, 8, new byte[] { 0, 19, 23, 29, 31, 37, 41 },
            null, new byte[] { 0, 19, 0, 23, 0, 29 });
        var target = new Rm2kPixelBuffer(2, 1);
        new RgssPngImage(keyed, CancellationToken.None).DecodeInto(target, CancellationToken.None);
        AssertEq(target.Pixels[3], (byte)0);
        AssertEq(target.Pixels[7], (byte)255);
    }

    public void Test_RejectedPngsAreRefusedNotHalfDecoded()
    {
        var valid = Png(1, 1, 6, 8, new byte[] { 0, 1, 2, 3, 4 });
        var crc = (byte[])valid.Clone(); crc[29] ^= 1;
        var cases = new[]
        {
            crc, valid[..^12], valid.Concat(new byte[] { 0 }).ToArray(),
            Png(4097, 1, 6, 8, new byte[] { 0, 1, 2, 3, 4 }),
            Png(1, 1, 6, 8, new byte[] { 5, 1, 2, 3, 4 }),
            Png(1, 1, 6, 8, new byte[] { 0, 1 }),
            Png(1, 1, 6, 8, new byte[4096]),
            Png(1, 1, 3, 8, new byte[] { 0, 2 }, new byte[] { 1, 2, 3 }),
            Png(1, 1, 0, 8, new byte[] { 0, 1 }),
            Png(1, 1, 6, 16, new byte[9]),
            Png(1, 1, 6, 8, new byte[] { 0, 1, 2, 3, 4 }, interlace: 1),
            Png(1, 1, 6, 8, new byte[] { 0, 1, 2, 3, 4 }, truncateZlib: true),
            new byte[] { 1, 2, 3 },
            new byte[RgssPngImage.MaximumFileBytes + 1],
        };
        for (var index = 0; index < cases.Length; index++)
        {
            var refused = false;
            try { var image = new RgssPngImage(cases[index], CancellationToken.None); image.DecodeInto(new Rm2kPixelBuffer(image.Width, image.Height), CancellationToken.None); }
            catch (Exception) { refused = true; }
            AssertTrue(refused, "broken PNG case " + index + " must be refused");
        }
    }

    public void Test_CancellationStopsDecoding()
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var stopped = false;
        try { new RgssPngImage(Png(1, 1, 6, 8, new byte[] { 0, 1, 2, 3, 4 }), cancellation.Token); }
        catch (OperationCanceledException) { stopped = true; }
        AssertTrue(stopped);
    }

    private static int PngPaeth(int a, int b, int c)
    {
        var prediction = a + b - c;
        var distances = new[] { Math.Abs(prediction - a), Math.Abs(prediction - b), Math.Abs(prediction - c) };
        var minimum = distances.Min();
        return distances[0] == minimum ? a : distances[1] == minimum ? b : c;
    }

    internal static byte[] Png(int width, int height, int type, int depth, byte[] rows,
        byte[]? palette = null, byte[]? transparency = null, byte interlace = 0, bool truncateZlib = false)
    {
        using var output = new MemoryStream();
        output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        void Chunk(string name, byte[] body)
        {
            var kind = Encoding.ASCII.GetBytes(name);
            Span<byte> value = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(value, body.Length); output.Write(value);
            output.Write(kind); output.Write(body);
            uint crc = uint.MaxValue;
            foreach (var item in kind.Concat(body))
            {
                crc ^= item;
                for (var bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xedb88320u : crc >> 1;
            }
            BinaryPrimitives.WriteUInt32BigEndian(value, ~crc); output.Write(value);
        }
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = (byte)depth; header[9] = (byte)type; header[12] = interlace;
        Chunk("IHDR", header);
        if (palette != null) Chunk("PLTE", palette);
        if (transparency != null) Chunk("tRNS", transparency);
        using var compressed = new MemoryStream();
        using (var deflate = new ZLibStream(compressed, CompressionLevel.SmallestSize, true)) deflate.Write(rows);
        var data = compressed.ToArray();
        if (truncateZlib) data = data[..^4];
        // Legal consecutive IDAT chunks exercise stream joining independently of row boundaries.
        Chunk("IDAT", data[..(data.Length / 2)]); Chunk("IDAT", data[(data.Length / 2)..]);
        Chunk("IEND", Array.Empty<byte>());
        return output.ToArray();
    }
}
