using System;
using System.IO;
using System.Runtime.InteropServices;

namespace ImageGallery
{
    internal sealed class Pixels
    {
        public int Width;
        public int Height;
        public byte[] Bgra; // bottom-up, which both Unity textures and CF_DIB expect
    }

    // GDI+ so decoding and scaling stay off the main thread
    internal static class Native
    {
        private const int Argb32 = 0x26200A;

        private static IntPtr _token;
        private static readonly object StartLock = new object();

        public static Pixels Load(string path, int maxWidth, int maxHeight)
        {
            Start();
            Check(GdipLoadImageFromFile(path, out var image));
            try
            {
                Check(GdipGetImageWidth(image, out var w));
                Check(GdipGetImageHeight(image, out var h));
                double scale = Math.Min(1.0, Math.Min((double)maxWidth / w, (double)maxHeight / h));
                var result = new Pixels
                {
                    Width = Math.Max(1, (int)(w * scale)),
                    Height = Math.Max(1, (int)(h * scale))
                };
                result.Bgra = new byte[result.Width * result.Height * 4];
                Draw(image, result);
                return result;
            }
            finally { GdipDisposeImage(image); }
        }

        private static void Draw(IntPtr image, Pixels target)
        {
            var pin = GCHandle.Alloc(target.Bgra, GCHandleType.Pinned);
            var bitmap = IntPtr.Zero;
            var graphics = IntPtr.Zero;
            try
            {
                int stride = target.Width * 4;
                var lastRow = IntPtr.Add(pin.AddrOfPinnedObject(), stride * (target.Height - 1));
                Check(GdipCreateBitmapFromScan0(target.Width, target.Height, -stride, Argb32, lastRow, out bitmap));
                Check(GdipGetImageGraphicsContext(bitmap, out graphics));
                GdipSetInterpolationMode(graphics, 7);
                GdipSetPixelOffsetMode(graphics, 2);
                Check(GdipDrawImageRectI(graphics, image, 0, 0, target.Width, target.Height));
            }
            finally
            {
                if (graphics != IntPtr.Zero) GdipDeleteGraphics(graphics);
                if (bitmap != IntPtr.Zero) GdipDisposeImage(bitmap);
                pin.Free();
            }
        }

        public static void SaveJpeg(Pixels p, string path)
        {
            Start();
            var jpeg = new Guid("557cf401-1a04-11d3-9a73-0000f81ef32e");
            var pin = GCHandle.Alloc(p.Bgra, GCHandleType.Pinned);
            var bitmap = IntPtr.Zero;
            try
            {
                int stride = p.Width * 4;
                var lastRow = IntPtr.Add(pin.AddrOfPinnedObject(), stride * (p.Height - 1));
                Check(GdipCreateBitmapFromScan0(p.Width, p.Height, -stride, Argb32, lastRow, out bitmap));
                Check(GdipSaveImageToFile(bitmap, path, ref jpeg, IntPtr.Zero));
            }
            finally
            {
                if (bitmap != IntPtr.Zero) GdipDisposeImage(bitmap);
                pin.Free();
            }
        }

        public static bool CopyToClipboard(Pixels p)
        {
            const uint CfDib = 8;
            const int Header = 40;

            var memory = GlobalAlloc(0x0002, (UIntPtr)(Header + p.Bgra.Length));
            if (memory == IntPtr.Zero) return false;

            var data = GlobalLock(memory);
            var header = new byte[Header];
            using (var writer = new BinaryWriter(new MemoryStream(header)))
            {
                writer.Write(Header);
                writer.Write(p.Width);
                writer.Write(p.Height);
                writer.Write((short)1);
                writer.Write((short)32);
            }
            Marshal.Copy(header, 0, data, Header);
            Marshal.Copy(p.Bgra, 0, IntPtr.Add(data, Header), p.Bgra.Length);
            GlobalUnlock(memory);

            bool ok = false;
            if (OpenClipboard(GetActiveWindow()))
            {
                EmptyClipboard();
                ok = SetClipboardData(CfDib, memory) != IntPtr.Zero;
                CloseClipboard();
            }
            if (!ok) GlobalFree(memory);
            return ok;
        }

        public static bool Recycle(string path)
        {
            var from = Marshal.StringToHGlobalUni(Path.GetFullPath(path) + "\0");
            try
            {
                var op = new FileOp
                {
                    Func = 3,
                    From = from,
                    // recycle bin, silent, but still warn if Windows would delete for good
                    Flags = 0x0040 | 0x0010 | 0x0004 | 0x0400 | 0x4000
                };
                return SHFileOperationW(ref op) == 0 && !File.Exists(path);
            }
            finally { Marshal.FreeHGlobal(from); }
        }

        private static void Start()
        {
            lock (StartLock)
            {
                if (_token != IntPtr.Zero) return;
                var input = new StartupInput { Version = 1 };
                Check(GdiplusStartup(out _token, ref input, IntPtr.Zero));
            }
        }

        private static void Check(int status)
        {
            if (status != 0) throw new InvalidOperationException("GDI+ status " + status);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct StartupInput
        {
            public int Version;
            public IntPtr DebugCallback;
            public int SuppressThread;
            public int SuppressCodecs;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FileOp
        {
            public IntPtr Window;
            public uint Func;
            public IntPtr From;
            public IntPtr To;
            public ushort Flags;
            public int Aborted;
            public IntPtr Mappings;
            public IntPtr Title;
        }

        [DllImport("gdiplus.dll")] private static extern int GdiplusStartup(out IntPtr token, ref StartupInput input, IntPtr output);
        [DllImport("gdiplus.dll", CharSet = CharSet.Unicode)] private static extern int GdipLoadImageFromFile(string path, out IntPtr image);
        [DllImport("gdiplus.dll")] private static extern int GdipGetImageWidth(IntPtr image, out uint width);
        [DllImport("gdiplus.dll")] private static extern int GdipGetImageHeight(IntPtr image, out uint height);
        [DllImport("gdiplus.dll")] private static extern int GdipCreateBitmapFromScan0(int width, int height, int stride, int format, IntPtr scan0, out IntPtr bitmap);
        [DllImport("gdiplus.dll")] private static extern int GdipGetImageGraphicsContext(IntPtr image, out IntPtr graphics);
        [DllImport("gdiplus.dll")] private static extern int GdipSetInterpolationMode(IntPtr graphics, int mode);
        [DllImport("gdiplus.dll")] private static extern int GdipSetPixelOffsetMode(IntPtr graphics, int mode);
        [DllImport("gdiplus.dll")] private static extern int GdipDrawImageRectI(IntPtr graphics, IntPtr image, int x, int y, int width, int height);
        [DllImport("gdiplus.dll")] private static extern int GdipDeleteGraphics(IntPtr graphics);
        [DllImport("gdiplus.dll")] private static extern int GdipDisposeImage(IntPtr image);
        [DllImport("gdiplus.dll", CharSet = CharSet.Unicode)] private static extern int GdipSaveImageToFile(IntPtr image, string path, ref Guid encoder, IntPtr settings);

        [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr memory);
        [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr memory);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr memory);
        [DllImport("user32.dll")] private static extern IntPtr GetActiveWindow();
        [DllImport("user32.dll")] private static extern bool OpenClipboard(IntPtr window);
        [DllImport("user32.dll")] private static extern bool EmptyClipboard();
        [DllImport("user32.dll")] private static extern bool CloseClipboard();
        [DllImport("user32.dll")] private static extern IntPtr SetClipboardData(uint format, IntPtr memory);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHFileOperationW(ref FileOp op);
    }
}
