using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ImageGallery
{
    // Small JPEG copies on disk, so a 4 MB screenshot is only scaled down once
    internal static class ThumbCache
    {
        public const int Width = 360;
        public const int Height = 203;

        public static string Folder;

        public static Pixels Load(string file)
        {
            var cached = PathFor(file);
            if (File.Exists(cached))
            {
                try { return Native.Load(cached, Width, Height); }
                catch (InvalidOperationException) { }
            }

            var pixels = Native.Load(file, Width, Height);
            try
            {
                Directory.CreateDirectory(Folder);
                var temp = cached + ".tmp";
                Native.SaveJpeg(pixels, temp);
                File.Delete(cached);
                File.Move(temp, cached);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) { }
            return pixels;
        }

        public static void Remove(string cached)
        {
            try { File.Delete(cached); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        // drops copies of screenshots that are gone or changed
        public static void Prune(IEnumerable<string> files)
        {
            if (!Directory.Exists(Folder)) return;

            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
                if (File.Exists(file)) keep.Add(PathFor(file));

            foreach (var cached in Directory.GetFiles(Folder, "*.jpg*"))
                if (!keep.Contains(cached)) Remove(cached);
        }

        public static string PathFor(string file)
        {
            var info = new FileInfo(file);
            var key = $"{info.FullName.ToLowerInvariant()}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
            var hash = SHA1.HashData(Encoding.UTF8.GetBytes(key));
            return Path.Combine(Folder, Convert.ToHexString(hash) + ".jpg");
        }
    }
}
