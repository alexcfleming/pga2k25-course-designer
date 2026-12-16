using System.Buffers.Binary;
using System.Text;
using Pga2K25.View3D;

namespace Pga2K25.Tests;

/// <summary>6.0: the drone playthrough's MP4 file, read back box by box.</summary>
[Trait("Area", "Products")]
public class Mp4WriterTests
{
    static readonly byte[] AvcC = [1, 0x64, 0, 0x28, 0xFF, 0xE1, 0, 4, 0x67, 0x64, 0, 0x28, 1, 0, 4, 0x68, 0xEE, 0x3C, 0x80];

    record Box(string Type, long Start, long Size, byte[] File)
    {
        public int Header => BinaryPrimitives.ReadUInt32BigEndian(File.AsSpan((int)Start)) == 1 ? 16 : 8;
        public ReadOnlySpan<byte> Body => File.AsSpan((int)(Start + Header), (int)(Size - Header));
        public uint U32(int at) => BinaryPrimitives.ReadUInt32BigEndian(Body[at..]);
    }

    static List<Box> Boxes(byte[] f, long from, long to)
    {
        var list = new List<Box>();
        for (long p = from; p < to;)
        {
            long size = BinaryPrimitives.ReadUInt32BigEndian(f.AsSpan((int)p));
            string type = Encoding.ASCII.GetString(f, (int)p + 4, 4);
            if (size == 1) size = (long)BinaryPrimitives.ReadUInt64BigEndian(f.AsSpan((int)p + 8));
            Assert.InRange(size, 8, to - p);
            list.Add(new Box(type, p, size, f)); p += size;
        }
        return list;
    }

    static Box Find(byte[] f, Box parent, params string[] path)
    {
        // Containers' children start after the header (stsd and dref have 8 more bytes; sample entries their own fields).
        var box = parent;
        foreach (var name in path)
        {
            int skip = box.Type switch { "stsd" or "dref" => 8, "avc1" => 78, "mp4a" => 28, _ => 0 };
            box = Boxes(f, box.Start + box.Header + skip, box.Start + box.Size).Single(b => b.Type == name);
        }
        return box;
    }

    [Fact]
    public void Writes_a_playable_index_for_video_and_audio_samples()
    {
        var video = Enumerable.Range(0, 45).Select(i => Enumerable.Repeat((byte)i, 100 + i * 7).ToArray()).ToList();
        var audio = Enumerable.Range(0, 70).Select(i => Enumerable.Repeat((byte)(200 + i % 50), 50 + i).ToArray()).ToList();
        var ms = new MemoryStream();
        using (var w = new Mp4Writer(ms, 1920, 1080, 30, AvcC))
        {
            w.SetAudioConfig(Mp4Writer.AacConfig(48000, 2));
            for (int i = 0; i < video.Count; i++) { w.AddVideo(video[i], keyFrame: i % 30 == 0); if (i < audio.Count) w.AddAudio(audio[i]); }
            for (int i = video.Count; i < audio.Count; i++) w.AddAudio(audio[i]);
            w.Finish();
        }
        var f = ms.ToArray();
        var top = Boxes(f, 0, f.Length);
        Assert.Equal(["ftyp", "mdat", "moov"], top.Select(b => b.Type));
        var moov = top[2];
        Assert.Equal(1500u, Find(f, moov, "mvhd").U32(16));   // 45 frames at 30 fps, in ms (audio 70 × 1024 / 48 kHz = 1.49 s)
        var traks = Boxes(f, moov.Start + 8, moov.Start + moov.Size).Where(b => b.Type == "trak").ToList();
        Assert.Equal(2, traks.Count);

        foreach (var (trak, samples, handler) in new[] { (traks[0], video, "vide"), (traks[1], audio, "soun") })
        {
            Assert.Equal(handler, Encoding.ASCII.GetString(Find(f, trak, "mdia", "hdlr").Body[8..12]));
            var stbl = Find(f, trak, "mdia", "minf", "stbl");
            var stsz = Find(f, stbl, "stsz"); var stco = Find(f, stbl, "stco");
            Assert.Equal((uint)samples.Count, stsz.U32(8));
            Assert.Equal((uint)samples.Count, stco.U32(4));
            for (int i = 0; i < samples.Count; i++)
            {
                int size = (int)stsz.U32(12 + 4 * i), at = (int)stco.U32(8 + 4 * i);
                Assert.Equal(samples[i], f.AsSpan(at, size).ToArray());   // each entry points at its own bytes in mdat
            }
        }
        var vstbl = Find(f, traks[0], "mdia", "minf", "stbl");
        Assert.Equal(AvcC, Find(f, vstbl, "stsd", "avc1", "avcC").Body.ToArray());
        var stss = Find(f, vstbl, "stss");
        Assert.Equal([1u, 31u], new[] { stss.U32(8), stss.U32(12) });
        Assert.Equal(90000u / 30, Find(f, vstbl, "stts").U32(12));
        var esds = Find(f, Find(f, traks[1], "mdia", "minf", "stbl"), "stsd", "mp4a", "esds").Body.ToArray();
        Assert.Equal(0x03, esds[4]);
        Assert.Equal(new byte[] { 0x11, 0x90 }, esds.Skip(esds.Length - 5 - 2 - 1).Take(2).ToArray());   // AAC-LC, 48 kHz, stereo
    }

    [Fact]
    public void Video_must_start_on_a_key_frame()
    {
        using var w = new Mp4Writer(new MemoryStream(), 640, 360, 30, AvcC);
        Assert.Throws<InvalidOperationException>(() => w.AddVideo([1, 2, 3], keyFrame: false));
    }
}
