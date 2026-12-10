using System.Runtime.InteropServices;
using System.Text;

namespace Working
{
    public class IniConfig
    {
        private const int DefaultBufferSize = 4096;
        private const int MaxBufferSize = 65536;

        public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "config.ini");

        public string iniPath;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool WritePrivateProfileString(string? section, string? key, string? val, string filePath);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetPrivateProfileString(
            string? section,
            string? key,
            string def,
            StringBuilder retVal,
            int size,
            string filePath);

        public IniConfig(string path)
        {
            iniPath = path;
        }

        public bool FileExist() => File.Exists(iniPath);

        public string ReadKey(string key) => ReadKey("default", key);

        public void WriteKey(string key, string value) =>
            WritePrivateProfileString("default", key, value, iniPath);

        public void DeleteKey(string key) =>
            WritePrivateProfileString("default", key, null, iniPath);

        public string ReadKey(string? section, string? key)
        {
            int size = DefaultBufferSize;
            while (true)
            {
                var buffer = new StringBuilder(size);
                int len = GetPrivateProfileString(section, key, "", buffer, size, iniPath);
                if (len < size - 1 || size >= MaxBufferSize)
                    return buffer.ToString();
                size = Math.Min(size * 2, MaxBufferSize);
            }
        }

        public void WriteKey(string? section, string? key, string? value) =>
            WritePrivateProfileString(section, key, value, iniPath);

        public void DeleteKey(string? section, string? key) =>
            WritePrivateProfileString(section, key, null, iniPath);

        public void DeleteSection(string section) =>
            WriteKey(section, null, null);

        public void DeleteAllSection() =>
            WriteKey(null, null, null);
    }
}
