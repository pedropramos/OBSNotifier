using System;
using System.IO;

namespace OBSNotifier.Lite
{
    internal static class Utils
    {
        public static string GetShortPath(string path, uint chars)
        {
            if (string.IsNullOrEmpty(path) || chars <= 0)
                return "";

            string short_name;
            if (path.Length > chars)
            {
                short_name = path.Substring(path.Length - (int)chars);
                var slash_pos = short_name.IndexOf(Path.DirectorySeparatorChar);
                if (slash_pos == -1)
                    slash_pos = short_name.IndexOf(Path.AltDirectorySeparatorChar);

                if (slash_pos == -1)
                    short_name = "..." + short_name;
                else
                    short_name = "..." + short_name.Substring(slash_pos);
            }
            else
            {
                short_name = path;
            }
            return short_name;
        }
    }
}
