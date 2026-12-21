using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace OBSNotifier.Lite
{
    internal static class ThumbnailLoader
    {
        static readonly string[] ImageExtensions = new string[]
        {
            ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff",
        };

        public static BitmapSource LoadThumbnail(string path, int size)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return null;

            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (Array.IndexOf(ImageExtensions, ext) >= 0)
            {
                var image = LoadImage(path, size);
                if (image != null)
                    return image;
            }
            else
            {
                var videoFrame = LoadFfmpegFrame(path, size);
                if (videoFrame != null)
                    return videoFrame;
            }

            return LoadShellThumbnail(path, size);
        }

        static BitmapSource LoadFfmpegFrame(string path, int size)
        {
            // Seek near the end first (most relevant for replay buffer clips),
            // then fall back to an early frame if the last frame cannot be read.
            var lastFrame = RunFfmpeg(path, size, "-sseof -0.1");
            if (lastFrame != null)
                return lastFrame;

            return RunFfmpeg(path, size, "-ss 0.5");
        }

        static BitmapSource RunFfmpeg(string path, int size, string seekArgs)
        {
            string ffmpeg = FindFfmpeg();
            if (ffmpeg == null)
                return null;

            try
            {
                string filter = string.Format(
                    "scale={0}:{0}:force_original_aspect_ratio=increase,crop={0}:{0}",
                    size);
                string args = string.Format(
                    "-loglevel error -nostdin {0} -i \"{1}\" -frames:v 1 -vf \"{2}\" -f image2pipe -vcodec png -",
                    seekArgs,
                    path,
                    filter);

                var startInfo = new ProcessStartInfo
                {
                    FileName = ffmpeg,
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };

                using (var process = new Process { StartInfo = startInfo })
                {
                    process.Start();
                    var output = new MemoryStream();
                    var stdoutTask = process.StandardOutput.BaseStream.CopyToAsync(output);
                    var stderrTask = process.StandardError.ReadToEndAsync();

                    if (!process.WaitForExit(4000))
                    {
                        try { process.Kill(); } catch { }
                        return null;
                    }

                    try { stdoutTask.Wait(1000); } catch { }
                    try { stderrTask.Wait(1000); } catch { }

                    if (process.ExitCode != 0 || output.Length == 0)
                        return null;

                    output.Position = 0;
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.StreamSource = output;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    return bitmap;
                }
            }
            catch
            {
                return null;
            }
        }

        static string FindFfmpeg()
        {
            string overridePath = Environment.GetEnvironmentVariable("OBS_NOTIFIER_FFMPEG");
            if (!string.IsNullOrWhiteSpace(overridePath) && File.Exists(overridePath))
                return overridePath;

            string fileName = "ffmpeg.exe";
            string pathVar = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathVar.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string candidate = Path.Combine(dir.Trim(), fileName);
                    if (File.Exists(candidate))
                        return candidate;
                }
                catch
                {
                }
            }
            return null;
        }

        static BitmapSource LoadImage(string path, int size)
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = size;
                bitmap.UriSource = new Uri(path);
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
            catch
            {
                return null;
            }
        }

        static BitmapSource LoadShellThumbnail(string path, int size)
        {
            IShellItemImageFactory factory = null;
            IntPtr hBitmap = IntPtr.Zero;
            try
            {
                SHCreateItemFromParsingName(path, IntPtr.Zero, IID_IShellItemImageFactory, out factory);
                var nativeSize = new NativeSize { cx = size, cy = size };
                var flags = SIIGBF.SIIGBF_THUMBNAILONLY | SIIGBF.SIIGBF_CROPTOSQUARE;
                if (factory.GetImage(nativeSize, flags, out hBitmap) != 0 || hBitmap == IntPtr.Zero)
                    return null;

                var source = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (hBitmap != IntPtr.Zero)
                    DeleteObject(hBitmap);
                if (factory != null)
                    Marshal.ReleaseComObject(factory);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct NativeSize
        {
            public int cx;
            public int cy;
        }

        [Flags]
        enum SIIGBF
        {
            SIIGBF_RESIZETOFIT = 0x00,
            SIIGBF_BIGGERSIZEOK = 0x01,
            SIIGBF_MEMORYONLY = 0x02,
            SIIGBF_ICONONLY = 0x04,
            SIIGBF_THUMBNAILONLY = 0x08,
            SIIGBF_INCACHEONLY = 0x10,
            SIIGBF_CROPTOSQUARE = 0x20,
            SIIGBF_WIDETHUMBNAILS = 0x40,
            SIIGBF_ICONBACKGROUND = 0x80,
            SIIGBF_SCALEUP = 0x100,
        }

        [ComImport]
        [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage(NativeSize size, SIIGBF flags, out IntPtr phbm);
        }

        static readonly Guid IID_IShellItemImageFactory = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
            IntPtr pbc,
            [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool DeleteObject(IntPtr hObject);
    }
}
