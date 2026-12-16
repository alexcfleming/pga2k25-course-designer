using System.Buffers.Binary;
using System.Text;

namespace Pga2K25.View3D;

/// <summary>
/// Writes an MP4 file with one H.264 video track and, optionally, one AAC audio track, as the samples arrive: each
/// encoded frame goes straight to the file's media data, and only the small sample tables are kept until
/// <see cref="Finish"/> writes the index (the moov box) at the end. One sample per chunk keeps the tables simple.
/// Video samples are length-prefixed H.264 (AVCC) with the encoder's AVCDecoderConfigurationRecord; audio samples
/// are raw AAC frames with the encoder's AudioSpecificConfig.
/// </summary>
public sealed class Mp4Writer : IDisposable
{
    const uint VideoScale = 90_000;
    readonly Stream _out;
    readonly long _mdatStart;
    readonly int _width, _height, _fps;
    readonly byte[] _avcC;
    readonly int _sampleRate, _channels;
    byte[]? _audioConfig;
    readonly List<(long Offset, int Size, bool Key)> _video = [];
    readonly List<(long Offset, int Size)> _audio = [];
    bool _finished;

    public Mp4Writer(Stream output, int width, int height, int fps, byte[] avcDecoderConfig, int audioSampleRate = 48_000, int audioChannels = 2)
    {
        if (avcDecoderConfig.Length < 7 || avcDecoderConfig[0] != 1) throw new ArgumentException("Not an AVC decoder configuration record.", nameof(avcDecoderConfig));
        _out = output; _width = width; _height = height; _fps = fps; _avcC = avcDecoderConfig;
        _sampleRate = audioSampleRate; _channels = audioChannels;
        WriteBox("ftyp", b => { b.Ascii("isom"); b.U32(512); b.Ascii("isom"); b.Ascii("iso2"); b.Ascii("avc1"); b.Ascii("mp41"); });
        _mdatStart = _out.Position;
        _out.Write([0, 0, 0, 1, (byte)'m', (byte)'d', (byte)'a', (byte)'t', 0, 0, 0, 0, 0, 0, 0, 0]);   // 64-bit size, set in Finish
    }

    public int VideoFrames => _video.Count;
    public int AudioFrames => _audio.Count;

    /// <summary>The audio's AudioSpecificConfig (from the encoder); without one, AAC-LC at the given rate and channels is assumed.</summary>
    public void SetAudioConfig(byte[] config) => _audioConfig = config;

    public void AddVideo(ReadOnlySpan<byte> sample, bool keyFrame)
    {
        if (_video.Count == 0 && !keyFrame) throw new InvalidOperationException("The first video frame must be a key frame.");
        _video.Add((_out.Position, sample.Length, keyFrame)); _out.Write(sample);
    }

    /// <summary>One AAC frame (1,024 samples).</summary>
    public void AddAudio(ReadOnlySpan<byte> frame) { _audio.Add((_out.Position, frame.Length)); _out.Write(frame); }

    public TimeSpan Duration => TimeSpan.FromSeconds((double)_video.Count / _fps);

    public void Finish()
    {
        if (_finished) return;
        _finished = true;
        if (_video.Count == 0) throw new InvalidOperationException("No video frames were written.");
        long end = _out.Position;
        _out.Position = _mdatStart + 8;
        Span<byte> size = stackalloc byte[8]; BinaryPrimitives.WriteUInt64BigEndian(size, (ulong)(end - _mdatStart)); _out.Write(size);
        _out.Position = end;
        bool large = end > uint.MaxValue;
        uint delta = VideoScale / (uint)_fps;
        ulong videoUnits = (ulong)_video.Count * delta;
        ulong audioUnits = (ulong)_audio.Count * 1024;
        uint movieMs = (uint)Math.Ceiling(Math.Max(videoUnits * 1000.0 / VideoScale, _audio.Count > 0 ? audioUnits * 1000.0 / _sampleRate : 0));
        WriteBox("moov", moov =>
        {
            moov.Box("mvhd", b =>
            {
                b.U32(0); b.U32(0); b.U32(0); b.U32(1000); b.U32(movieMs);
                b.U32(0x00010000); b.U16(0x0100); b.U16(0); b.U32(0); b.U32(0);
                Matrix(b); for (int i = 0; i < 6; i++) b.U32(0);
                b.U32(_audio.Count > 0 ? 3u : 2u);
            });
            Track(moov, 1, isVideo: true, (uint)Math.Ceiling(videoUnits * 1000.0 / VideoScale), VideoScale, (uint)videoUnits,
                stsd => stsd.Box("avc1", b =>
                {
                    b.Zero(6); b.U16(1); b.Zero(16); b.U16((ushort)_width); b.U16((ushort)_height);
                    b.U32(0x00480000); b.U32(0x00480000); b.U32(0); b.U16(1); b.Zero(32); b.U16(0x0018); b.U16(0xFFFF);
                    b.Box("avcC", c => c.Bytes(_avcC));
                }),
                _video.Count, delta, _video.Select(s => s.Size), _video.Select(s => s.Offset), _video.Select((s, i) => (s.Key, i)).Where(x => x.Key).Select(x => (uint)x.i + 1).ToList(), large);
            if (_audio.Count > 0)
                Track(moov, 2, isVideo: false, (uint)Math.Ceiling(audioUnits * 1000.0 / _sampleRate), (uint)_sampleRate, (uint)audioUnits,
                    stsd => stsd.Box("mp4a", b =>
                    {
                        b.Zero(6); b.U16(1); b.Zero(8); b.U16((ushort)_channels); b.U16(16); b.U16(0); b.U16(0); b.U32((uint)_sampleRate << 16);
                        b.Box("esds", e => { e.U32(0); Esds(e, _audioConfig ?? AacConfig(_sampleRate, _channels)); });
                    }),
                    _audio.Count, 1024, _audio.Select(s => s.Size), _audio.Select(s => s.Offset), null, large);
        });
        _out.Flush();
    }

    public void Dispose() { }

    void Track(BoxWriter moov, uint id, bool isVideo, uint durationMs, uint timescale, uint duration, Action<BoxWriter> sampleEntry,
        int count, uint delta, IEnumerable<int> sizes, IEnumerable<long> offsets, List<uint>? sync, bool large) =>
        moov.Box("trak", trak =>
        {
            trak.Box("tkhd", b =>
            {
                b.U32(0x00000003); b.U32(0); b.U32(0); b.U32(id); b.U32(0); b.U32(durationMs); b.U32(0); b.U32(0);
                b.U16(0); b.U16(isVideo ? (ushort)0 : (ushort)1); b.U16(isVideo ? (ushort)0 : (ushort)0x0100); b.U16(0);
                Matrix(b); b.U32(isVideo ? (uint)_width << 16 : 0); b.U32(isVideo ? (uint)_height << 16 : 0);
            });
            trak.Box("mdia", mdia =>
            {
                mdia.Box("mdhd", b => { b.U32(0); b.U32(0); b.U32(0); b.U32(timescale); b.U32(duration); b.U16(0x55C4); b.U16(0); });   // language "und"
                mdia.Box("hdlr", b => { b.U32(0); b.U32(0); b.Ascii(isVideo ? "vide" : "soun"); b.Zero(12); b.Bytes(Encoding.ASCII.GetBytes(isVideo ? "Video\0" : "Sound\0")); });
                mdia.Box("minf", minf =>
                {
                    if (isVideo) minf.Box("vmhd", b => { b.U32(1); b.Zero(8); });
                    else minf.Box("smhd", b => { b.U32(0); b.U32(0); });
                    minf.Box("dinf", d => d.Box("dref", r => { r.U32(0); r.U32(1); r.Box("url ", u => u.U32(1)); }));
                    minf.Box("stbl", stbl =>
                    {
                        stbl.Box("stsd", s => { s.U32(0); s.U32(1); sampleEntry(s); });
                        stbl.Box("stts", s => { s.U32(0); s.U32(1); s.U32((uint)count); s.U32(delta); });
                        if (sync is not null) stbl.Box("stss", s => { s.U32(0); s.U32((uint)sync.Count); foreach (var n in sync) s.U32(n); });
                        stbl.Box("stsc", s => { s.U32(0); s.U32(1); s.U32(1); s.U32(1); s.U32(1); });
                        stbl.Box("stsz", s => { s.U32(0); s.U32(0); s.U32((uint)count); foreach (var z in sizes) s.U32((uint)z); });
                        if (large) stbl.Box("co64", s => { s.U32(0); s.U32((uint)count); foreach (var o in offsets) s.U64((ulong)o); });
                        else stbl.Box("stco", s => { s.U32(0); s.U32((uint)count); foreach (var o in offsets) s.U32((uint)o); });
                    });
                });
            });
        });

    static void Matrix(BoxWriter b) { b.U32(0x00010000); b.U32(0); b.U32(0); b.U32(0); b.U32(0x00010000); b.U32(0); b.U32(0); b.U32(0); b.U32(0x40000000); }

    /// <summary>The MPEG-4 elementary stream descriptor for AAC: ES_Descriptor › DecoderConfigDescriptor › DecoderSpecificInfo, then SLConfig.</summary>
    static void Esds(BoxWriter e, byte[] asc)
    {
        static void Tag(BoxWriter w, byte tag, int len) { w.U8(tag); w.U8((byte)(0x80 | (len >> 21 & 0x7F))); w.U8((byte)(0x80 | (len >> 14 & 0x7F))); w.U8((byte)(0x80 | (len >> 7 & 0x7F))); w.U8((byte)(len & 0x7F)); }
        int dsi = 5 + asc.Length, dcd = 13 + dsi, es = 3 + 5 + dcd + 5 + 1;
        Tag(e, 0x03, es); e.U16(2); e.U8(0);
        Tag(e, 0x04, dcd); e.U8(0x40); e.U8(0x15); e.U8(0); e.U16(0); e.U32(0); e.U32(0);
        Tag(e, 0x05, asc.Length); e.Bytes(asc);
        Tag(e, 0x06, 1); e.U8(2);
    }

    /// <summary>AudioSpecificConfig for AAC-LC.</summary>
    public static byte[] AacConfig(int sampleRate, int channels)
    {
        int[] rates = [96000, 88200, 64000, 48000, 44100, 32000, 24000, 22050, 16000, 12000, 11025, 8000, 7350];
        int idx = Array.IndexOf(rates, sampleRate); if (idx < 0) throw new ArgumentException($"Unsupported AAC sample rate {sampleRate}.");
        int bits = 2 << 11 | idx << 7 | channels << 3;
        return [(byte)(bits >> 8), (byte)bits];
    }

    void WriteBox(string type, Action<BoxWriter> body)
    {
        var w = new BoxWriter(); w.Box(type, body);
        _out.Write(w.ToArray());
    }

    sealed class BoxWriter
    {
        readonly MemoryStream _m = new();
        public void U8(byte v) => _m.WriteByte(v);
        public void U16(ushort v) { Span<byte> s = stackalloc byte[2]; BinaryPrimitives.WriteUInt16BigEndian(s, v); _m.Write(s); }
        public void U32(uint v) { Span<byte> s = stackalloc byte[4]; BinaryPrimitives.WriteUInt32BigEndian(s, v); _m.Write(s); }
        public void U64(ulong v) { Span<byte> s = stackalloc byte[8]; BinaryPrimitives.WriteUInt64BigEndian(s, v); _m.Write(s); }
        public void Ascii(string s) => _m.Write(Encoding.ASCII.GetBytes(s));
        public void Bytes(byte[] b) => _m.Write(b);
        public void Zero(int n) { for (int i = 0; i < n; i++) _m.WriteByte(0); }
        public void Box(string type, Action<BoxWriter> body)
        {
            long start = _m.Position; U32(0); Ascii(type); body(this);
            long end = _m.Position; _m.Position = start; U32((uint)(end - start)); _m.Position = end;
        }
        public byte[] ToArray() => _m.ToArray();
    }
}
