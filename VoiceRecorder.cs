using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Dayfold
{
    public interface IVoiceRecorder : IDisposable
    {
        void Start();
        byte[] Stop();
    }

    public interface IAsyncVoiceRecorder : IVoiceRecorder
    {
        Task<byte[]> StopAsync();
    }

    internal sealed class VoiceRecorder : IAsyncVoiceRecorder
    {
        const int Rate = 16000, LimitSeconds = 300;
        internal const int MaxBytes = Rate * 2 * LimitSeconds;
        readonly object sync = new object();
        readonly Header[] header = new Header[1];
        byte[] pcm;
        IntPtr input;
        GCHandle dataPin, headerPin;
        Timer timer;
        bool prepared, disposed;
        int length;

        // One fixed buffer bounds capture even if the UI thread is blocked. No file
        // or unmanaged callbacks. The timer also releases the microphone at the limit.
        public void Start()
        {
            lock (sync) {
                if (disposed || pcm != null) throw new InvalidOperationException(UiLang.Pick("请重新开始录音。", "Please restart recording."));
                try {
                    var format = new Format { Tag = 1, Channels = 1, SampleRate = Rate, BytesPerSecond = Rate * 2, Align = 2, Bits = 16 };
                    IntPtr device;
                    if (waveInOpen(out device, UInt32.MaxValue, ref format, IntPtr.Zero, IntPtr.Zero, 0) != 0) throw new IOException();
                    input = device;
                    pcm = new byte[MaxBytes];
                    dataPin = GCHandle.Alloc(pcm, GCHandleType.Pinned);
                    header[0] = new Header { Data = dataPin.AddrOfPinnedObject(), Capacity = MaxBytes };
                    headerPin = GCHandle.Alloc(header, GCHandleType.Pinned);
                    IntPtr ptr = headerPin.AddrOfPinnedObject();
                    if (waveInPrepareHeader(input, ptr, HeaderSize) != 0) throw new IOException();
                    prepared = true;
                    if (waveInAddBuffer(input, ptr, HeaderSize) != 0 || waveInStart(input) != 0) throw new IOException();
                    timer = new Timer(delegate { lock (sync) { Finish(); } }, null, LimitSeconds * 1000, Timeout.Infinite);
                } catch (Exception) {
                    Dispose();
                    throw new InvalidOperationException(UiLang.Pick("无法开始录音。请检查默认麦克风、Windows 麦克风权限和设备占用情况。",
                        "Cannot record. Check the default microphone, Windows microphone access and whether another app is using the device."));
                }
            }
        }

        void Finish()
        {
            if (timer != null) { timer.Dispose(); timer = null; }
            if (input == IntPtr.Zero) return;
            if (prepared) {
                waveInStop(input);
                waveInReset(input);
                // Never unpin memory while a driver can still write into it.
                if (waveInUnprepareHeader(input, headerPin.AddrOfPinnedObject(), HeaderSize) != 0) return;
                prepared = false;
                length = header[0].Recorded;
            }
            if (headerPin.IsAllocated) headerPin.Free();
            if (dataPin.IsAllocated) dataPin.Free();
            if (waveInClose(input) == 0) input = IntPtr.Zero;
        }

        public byte[] Stop() { return StopAsync().GetAwaiter().GetResult(); }

        public Task<byte[]> StopAsync()
        {
            lock (sync) {
                try {
                    Finish();
                    if (disposed || dataPin.IsAllocated || length < Rate / 2 || length > MaxBytes || length % 2 != 0)
                        throw EmptyRecording();
                    // Transfer the released buffer to the worker. Closing the editor
                    // cannot clear it while the worker is reading it.
                    byte[] samples = pcm;
                    int size = length;
                    var work = Task.Run(() => {
                        try { return PrepareWave(samples, size); }
                        finally { Array.Clear(samples, 0, samples.Length); }
                    });
                    pcm = null;
                    return work;
                } finally { Dispose(); }
            }
        }

        public void Dispose()
        {
            lock (sync) {
                Finish();
                disposed = true;
                if (pcm != null && !dataPin.IsAllocated) { Array.Clear(pcm, 0, pcm.Length); pcm = null; }
            }
        }

        static InvalidOperationException EmptyRecording()
        {
            return new InvalidOperationException(UiLang.Pick("没有收到有效录音，请检查麦克风后重试。", "No usable recording. Check your microphone and retry."));
        }

        // Match VoicePCM.swift. Look for clear activity in 20 ms frames, but
        // use a much lower threshold (-60 dBFS) to protect quiet consonants.
        static byte[] PrepareWave(byte[] samples, int size)
        {
            const int frame = Rate * 2 / 50, padding = frame * 15;
            int first = size, last = 0, peak = 0, quiet = 0, loud = 0, voiced = 0, softest = 32768;
            for (int start = 0; start < size; start += frame) {
                int end = Math.Min(start + frame, size), max = 0, previous = 0, crossings = 0;
                for (int i = start; i < end; i += 2) {
                    int sample = (short)(samples[i] | (samples[i + 1] << 8));
                    if ((previous ^ sample) < 0) crossings++;
                    previous = sample;
                    max = Math.Max(max, Math.Abs(sample));
                }
                peak = Math.Max(peak, max);
                if (max <= 32) { quiet++; continue; }
                first = Math.Min(first, start);
                last = end;
                if (max >= 512) {
                    loud++;
                    if (crossings >= 2 && crossings <= 80) {
                        voiced++;
                        softest = Math.Min(softest, max);
                    }
                }
            }
            if (peak == 0) throw EmptyRecording();
            if (voiced < 6 || voiced * 3 < loud * 2) return Wave(samples, size);

            // Keep 300 ms on both sides. Never remove interior pauses or
            // bother with edge savings under 200 ms.
            int from = first >= padding + 10 * frame ? first - padding : 0;
            int to = size - last >= padding + 10 * frame ? last + padding : size;
            if (from != 0) Buffer.BlockCopy(samples, from, samples, 0, to - from);
            // One bounded gain for the whole clip, only with quiet background
            // and a varying level. Leave steady hum and high peaks alone.
            int gain = quiet >= 6 && peak >= softest * 2 && peak <= 6000 ? Math.Min(3, 12000 / peak) : 1;
            if (gain > 1) {
                for (int i = 0; i < to - from; i += 2) {
                    int value = (short)(samples[i] | (samples[i + 1] << 8)) * gain;
                    samples[i] = (byte)value;
                    samples[i + 1] = (byte)(value >> 8);
                }
            }
            return Wave(samples, to - from);
        }

        static byte[] Wave(byte[] samples, int size)
        {
            byte[] bytes = new byte[44 + size];
            using (var writer = new BinaryWriter(new MemoryStream(bytes))) {
                writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write(size + 36);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
                writer.Write((short)1); writer.Write((short)1);
                writer.Write(Rate); writer.Write(Rate * 2);
                writer.Write((short)2); writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(size);
                writer.Write(samples, 0, size);
            }
            return bytes;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct Format
        {
            public ushort Tag, Channels;
            public uint SampleRate, BytesPerSecond;
            public ushort Align, Bits, Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Header
        {
            public IntPtr Data;
            public int Capacity, Recorded;
            public IntPtr User;
            public uint Flags, Loops;
            public IntPtr Next, Reserved;
        }

        static readonly int HeaderSize = Marshal.SizeOf(typeof(Header));
        [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr input, uint device, ref Format format, IntPtr callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr input, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr input, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveInStart(IntPtr input);
        [DllImport("winmm.dll")] static extern int waveInStop(IntPtr input);
        [DllImport("winmm.dll")] static extern int waveInReset(IntPtr input);
        [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr input, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveInClose(IntPtr input);
    }
}
