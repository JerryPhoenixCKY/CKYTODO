using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Dayfold
{
    public interface IVoiceRecorder : IDisposable
    {
        void Start();
        byte[] Stop();
    }

    internal sealed class VoiceRecorder : IVoiceRecorder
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

        public byte[] Stop()
        {
            lock (sync) {
                try {
                    Finish();
                    if (disposed || length < Rate / 2 || length > MaxBytes || length % 2 != 0)
                        throw new InvalidOperationException(UiLang.Pick("没有收到有效录音，请检查麦克风后重试。", "No usable recording. Check your microphone and retry."));
                    return Wave(pcm, length);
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
