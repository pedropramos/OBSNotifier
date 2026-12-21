using System;
using System.IO;
using System.Text;

namespace OBSNotifier.Lite
{
    public enum NotificationKind : byte
    {
        ReplaySaved = 1,
        ScreenshotSaved = 2,
    }

    public sealed class NotificationPayload
    {
        public NotificationKind Kind { get; private set; }
        public string Title { get; private set; }
        public string FilePath { get; private set; }

        public NotificationPayload(NotificationKind kind, string title, string filePath)
        {
            Kind = kind;
            Title = title;
            FilePath = filePath;
        }

        public static NotificationPayload Parse(string[] args)
        {
            string type = null;
            string title = null;
            string path = null;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                string value = i + 1 < args.Length ? args[i + 1] : null;
                switch (arg)
                {
                    case "--type":
                        type = value;
                        i++;
                        break;
                    case "--title":
                        title = value;
                        i++;
                        break;
                    case "--path":
                        path = value;
                        i++;
                        break;
                }
            }

            NotificationKind kind;
            if (!Enum.TryParse(type, true, out kind) || !Enum.IsDefined(typeof(NotificationKind), kind))
                return null;

            if (string.IsNullOrWhiteSpace(path))
                return null;

            if (string.IsNullOrWhiteSpace(title))
            {
                title = kind == NotificationKind.ReplaySaved ? "Replay saved" : "Screenshot saved";
            }

            return new NotificationPayload(kind, title, path);
        }

        public void WriteTo(Stream stream)
        {
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                writer.Write((byte)Kind);
                writer.Write(Title ?? "");
                writer.Write(FilePath ?? "");
                writer.Flush();
            }
        }

        public static NotificationPayload ReadFrom(Stream stream)
        {
            using (var reader = new BinaryReader(stream, Encoding.UTF8, true))
            {
                byte kind = reader.ReadByte();
                if (!Enum.IsDefined(typeof(NotificationKind), kind))
                    return null;

                string title = reader.ReadString();
                string path = reader.ReadString();
                if (string.IsNullOrWhiteSpace(path))
                    return null;

                return new NotificationPayload((NotificationKind)kind, title, path);
            }
        }
    }
}
