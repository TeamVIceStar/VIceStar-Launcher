using System.Drawing.Imaging;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace SocialClubOverlay;

/// <summary>Shared, per-game frame and input mailbox used by the native render hook.</summary>
internal sealed unsafe class OverlayFrameBridge : IDisposable
{
    const uint Magic = 0x56534652; // VSFR
    const int HeaderSize = 64;
    const long MappingSize = 64L * 1024 * 1024;
    const int SequenceOffset = 8;
    const int WidthOffset = 12;
    const int HeightOffset = 16;
    const int VisibleOffset = 20;
    const int HostPidOffset = 24;
    const int InputSequenceOffset = 28;
    const int InputTypeOffset = 32;
    const int InputXOffset = 36;
    const int InputYOffset = 40;
    const int InputWheelOffset = 44;
    const int GameFrameCountOffset = 48;

    readonly MemoryMappedFile map;
    readonly MemoryMappedViewAccessor view;
    byte* pointer;
    int lastInputSequence;

    public OverlayFrameBridge(int gameProcessId)
    {
        string name = $"Local\\ViceStarOverlayFrame_{gameProcessId}";
        map = MemoryMappedFile.CreateOrOpen(name, MappingSize, MemoryMappedFileAccess.ReadWrite);
        view = map.CreateViewAccessor(0, MappingSize, MemoryMappedFileAccess.ReadWrite);
        byte* acquired = null;
        view.SafeMemoryMappedViewHandle.AcquirePointer(ref acquired);
        pointer = acquired + view.PointerOffset;
        *(uint*)(pointer + 0) = Magic;
        *(uint*)(pointer + 4) = 1;
        *(int*)(pointer + HostPidOffset) = Environment.ProcessId;
        *(int*)(pointer + GameFrameCountOffset) = 0;
    }

    public void Publish(Bitmap bitmap, bool visible)
    {
        if (bitmap.Width <= 0 || bitmap.Height <= 0 || HeaderSize + (long)bitmap.Width * bitmap.Height * 4 > MappingSize)
            return;

        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int seq = Interlocked.Increment(ref *(int*)(pointer + SequenceOffset)); // odd: writer owns frame
            if ((seq & 1) == 0) seq = Interlocked.Increment(ref *(int*)(pointer + SequenceOffset));
            *(int*)(pointer + WidthOffset) = bitmap.Width;
            *(int*)(pointer + HeightOffset) = bitmap.Height;
            *(int*)(pointer + VisibleOffset) = visible ? 1 : 0;

            byte* destination = pointer + HeaderSize;
            if (Ssse3.IsSupported && Sse2.IsSupported)
            {
                var channelSwap = Vector128.Create(
                    (byte)2, (byte)1, (byte)0, (byte)3, (byte)6, (byte)5, (byte)4, (byte)7,
                    (byte)10, (byte)9, (byte)8, (byte)11, (byte)14, (byte)13, (byte)12, (byte)15);
                var transparencyKey = Vector128.Create(
                    (byte)1, (byte)1, (byte)1, (byte)255, (byte)1, (byte)1, (byte)1, (byte)255,
                    (byte)1, (byte)1, (byte)1, (byte)255, (byte)1, (byte)1, (byte)1, (byte)255).AsInt32();
                for (int y = 0; y < bitmap.Height; y++)
                {
                    byte* source = (byte*)data.Scan0 + y * data.Stride;
                    byte* target = destination + y * bitmap.Width * 4;
                    int x = 0;
                    for (; x + 4 <= bitmap.Width; x += 4)
                    {
                        var bgra = Sse2.LoadVector128(source + x * 4);
                        var rgba = Ssse3.Shuffle(bgra, channelSwap);
                        var isKey = Sse2.CompareEqual(bgra.AsInt32(), transparencyKey).AsByte();
                        Sse2.Store(target + x * 4, Sse2.AndNot(isKey, rgba));
                    }
                    ConvertPixelsScalar(source, target, x, bitmap.Width);
                }
            }
            else
            {
                for (int y = 0; y < bitmap.Height; y++)
                {
                    byte* source = (byte*)data.Scan0 + y * data.Stride;
                    byte* target = destination + y * bitmap.Width * 4;
                    ConvertPixelsScalar(source, target, 0, bitmap.Width);
                }
            }
            Thread.MemoryBarrier();
            Interlocked.Increment(ref *(int*)(pointer + SequenceOffset)); // even: published
        }
        finally { bitmap.UnlockBits(data); }
    }

    static void ConvertPixelsScalar(byte* source, byte* target, int startX, int endX)
    {
        for (int x = startX; x < endX; x++)
        {
            byte b = source[x * 4], g = source[x * 4 + 1], r = source[x * 4 + 2], a = source[x * 4 + 3];
            byte* pixel = target + x * 4;
            if (r == 1 && g == 1 && b == 1 && a == 255)
                pixel[0] = pixel[1] = pixel[2] = pixel[3] = 0;
            else { pixel[0] = r; pixel[1] = g; pixel[2] = b; pixel[3] = a; }
        }
    }

    public bool TryReadInput(out NativeOverlayInput input)
    {
        int seq = Volatile.Read(ref *(int*)(pointer + InputSequenceOffset));
        if (seq == lastInputSequence) { input = default; return false; }
        Thread.MemoryBarrier();
        input = new NativeOverlayInput(
            *(int*)(pointer + InputTypeOffset),
            *(int*)(pointer + InputXOffset),
            *(int*)(pointer + InputYOffset),
            *(int*)(pointer + InputWheelOffset));
        lastInputSequence = seq;
        return input.Type != 0;
    }

    public uint ReadGameFrameCount() => unchecked((uint)Volatile.Read(ref *(int*)(pointer + GameFrameCountOffset)));

    public void Dispose()
    {
        if (pointer != null)
        {
            *(int*)(pointer + VisibleOffset) = 0;
            Thread.MemoryBarrier();
            view.SafeMemoryMappedViewHandle.ReleasePointer();
            pointer = null;
        }
        view.Dispose();
        map.Dispose();
    }
}

internal readonly record struct NativeOverlayInput(int Type, int X, int Y, int Wheel);
