using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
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
            // OBS saves HDR screenshots as JPEG XR.
            ".jxr", ".wdp", ".hdp",
        };

        public static bool IsImagePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return Array.IndexOf(ImageExtensions, ext) >= 0;
        }

        public static BitmapSource LoadThumbnail(string path, int size)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return null;

            if (IsImagePath(path))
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

        public static BitmapSource[] LoadVideoPreview(string path, int size, int fps, int seconds, int speed, CancellationToken token)
        {
            if (token.IsCancellationRequested || string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return null;

            string ffmpeg = FindFfmpeg();
            if (ffmpeg == null)
                return null;

            int outputSeconds = Math.Max(1, seconds / speed);
            string softwareFilter = BuildPreviewFilter(size, fps, speed, null);
            string[] filters = new string[]
            {
                BuildPreviewFilter(size, fps, speed, "p010le"),
                BuildPreviewFilter(size, fps, speed, "nv12"),
                softwareFilter,
            };
            string[] inputOptions = new string[]
            {
                "-hwaccel d3d11va -hwaccel_output_format d3d11",
                "-hwaccel d3d11va -hwaccel_output_format d3d11",
                "",
            };
            int[] timeouts = new int[] { 5000, 5000, 20000 };

            for (int i = 0; i < filters.Length; i++)
            {
                if (token.IsCancellationRequested)
                    return null;

                string args = string.Format(
                    "-loglevel error -nostdin -sseof -{0} {1} -i \"{2}\" -an -sn -dn -t {3} -vf \"{4}\" -f image2pipe -vcodec mjpeg -q:v 8 -",
                    seconds,
                    inputOptions[i],
                    path,
                    outputSeconds,
                    filters[i]);

                byte[] data = RunPreviewProcess(ffmpeg, args, timeouts[i], token);
                if (data != null)
                {
                    var frames = DecodeJpegFrames(data, token);
                    if (frames != null)
                        return frames;
                }
            }

            return null;
        }

        static string BuildPreviewFilter(int size, int fps, int speed, string hardwareFormat)
        {
            string scale = string.Format(
                "scale={0}:{0}:force_original_aspect_ratio=decrease,scale=trunc(iw/2)*2:trunc(ih/2)*2",
                size);
            if (hardwareFormat != null)
            {
                return string.Format(
                    "setpts=PTS/{0},fps={1},hwdownload,format={2},{3}",
                    speed,
                    fps,
                    hardwareFormat,
                    scale);
            }
            return string.Format(
                "setpts=PTS/{0},fps={1},{2}",
                speed,
                fps,
                scale);
        }

        static byte[] RunPreviewProcess(string ffmpeg, string args, int timeoutMs, CancellationToken token)
        {
            try
            {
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
                    using (token.Register(() =>
                    {
                        try
                        {
                            if (!process.HasExited)
                                process.Kill();
                        }
                        catch
                        {
                        }
                    }))
                    {
                        if (token.IsCancellationRequested)
                            return null;

                        var output = new MemoryStream();
                        var stdoutTask = process.StandardOutput.BaseStream.CopyToAsync(output);
                        var stderrTask = process.StandardError.ReadToEndAsync();

                        if (!process.WaitForExit(timeoutMs))
                        {
                            try { process.Kill(); } catch { }
                            return null;
                        }

                        try { stdoutTask.Wait(1000); } catch { }
                        try { stderrTask.Wait(1000); } catch { }

                        if (token.IsCancellationRequested || process.ExitCode != 0 || output.Length == 0)
                            return null;

                        return output.ToArray();
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        static BitmapSource[] DecodeJpegFrames(byte[] data, CancellationToken token)
        {
            var frames = new List<BitmapSource>();
            int pos = 0;
            while (pos < data.Length - 1 && !token.IsCancellationRequested)
            {
                int start = FindMarker(data, pos, 0xD8);
                if (start < 0)
                    break;

                int end = FindMarker(data, start + 2, 0xD9);
                if (end < 0)
                    break;

                int length = end + 2 - start;
                try
                {
                    using (var stream = new MemoryStream(data, start, length, false))
                    {
                        var bitmap = new BitmapImage();
                        bitmap.BeginInit();
                        bitmap.CacheOption = BitmapCacheOption.OnLoad;
                        bitmap.StreamSource = stream;
                        bitmap.EndInit();
                        bitmap.Freeze();
                        frames.Add(bitmap);
                    }
                }
                catch
                {
                }
                pos = end + 2;
            }

            return frames.Count > 0 ? frames.ToArray() : null;
        }

        static int FindMarker(byte[] data, int start, byte marker)
        {
            for (int i = start; i < data.Length - 1; i++)
            {
                if (data[i] == 0xFF && data[i + 1] == marker)
                    return i;
            }
            return -1;
        }

        static BitmapSource LoadFfmpegFrame(string path, int size)
        {
            // Aim for a keyframe a few seconds before the end of the clip.
            // Decoding only keyframes keeps extraction fast; snap to the
            // previous keyframe at or before the target, fall back to the
            // next keyframe, then to an early frame.
            var frame = RunFfmpeg(path, size, "-sseof -5 -noaccurate_seek -skip_frame nokey");
            if (frame != null)
                return frame;

            frame = RunFfmpeg(path, size, "-sseof -5 -skip_frame nokey");
            if (frame != null)
                return frame;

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
                    "scale={0}:{0}:force_original_aspect_ratio=decrease,scale=trunc(iw/2)*2:trunc(ih/2)*2",
                    size);
                string args = string.Format(
                    "-loglevel error -nostdin {0} -i \"{1}\" -an -sn -dn -frames:v 1 -vf \"{2}\" -f image2pipe -vcodec mjpeg -q:v 8 -",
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
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.DecodePixelWidth = size;
                    bitmap.StreamSource = stream;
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

        static BitmapSource LoadShellThumbnail(string path, int size)
        {
            IShellItemImageFactory factory = null;
            IntPtr hBitmap = IntPtr.Zero;
            try
            {
                SHCreateItemFromParsingName(path, IntPtr.Zero, IID_IShellItemImageFactory, out factory);
                var nativeSize = new NativeSize { cx = size, cy = size };
                var flags = SIIGBF.SIIGBF_THUMBNAILONLY;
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
