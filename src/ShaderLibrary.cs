using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Fishbowl
{
    // Loads the mod's shaders from the asset bundle once, as soon as the game starts.
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    internal class FishbowlStartup : MonoBehaviour
    {
        private void Start()
        {
            Log.Info("Version " + Assembly.GetExecutingAssembly().GetName().Version);
            ShaderLibrary.Load();
        }
    }

    internal static class ShaderLibrary
    {
        // Shaders stay alive after bundle.Unload(false) because this static map references them
        private static readonly Dictionary<string, Shader> shaders = new Dictionary<string, Shader>();
        private static bool loaded;

        public static Shader Get(string name)
        {
            Load();
            shaders.TryGetValue(name, out Shader shader);
            return shader;
        }

        public static void Load()
        {
            if (loaded)
                return;
            loaded = true;

            string fileName = BundleFileName();
            if (fileName == null)
            {
                Log.Error("No shader bundle for this platform (" + Application.platform + ", "
                    + SystemInfo.graphicsDeviceType + "): windows will stay stock");
                return;
            }

            string path = Path.Combine(KSPUtil.ApplicationRootPath, "GameData", "Fishbowl", "Shaders", fileName);
            if (!File.Exists(path))
            {
                Log.Error("Shader bundle missing: " + path + " (windows will stay stock)");
                return;
            }

            AssetBundle bundle = AssetBundle.LoadFromFile(path);
            if (bundle == null)
            {
                Log.Error("Could not load shader bundle " + path + " (" + DescribeFile(path)
                    + ", game runs Unity " + Application.unityVersion + "): windows will stay stock");
                return;
            }

            foreach (Shader shader in bundle.LoadAllAssets<Shader>())
            {
                shaders[shader.name] = shader;
                if (shader.isSupported)
                    Log.Info("Loaded shader " + shader.name);
                else
                    Log.Error("Shader " + shader.name + " is not supported on " + SystemInfo.graphicsDeviceType);
            }
            bundle.Unload(false);
        }

        // Size and the Unity version written in the UnityFS header, to tell a stale or damaged copy apart
        private static string DescribeFile(string path)
        {
            try
            {
                byte[] head = new byte[64];
                long length;
                using (FileStream stream = File.OpenRead(path))
                {
                    length = stream.Length;
                    stream.Read(head, 0, head.Length);
                }
                // "UnityFS\0", format (4 bytes), player version "5.x.x\0", then the editor version
                int pos = 0;
                string signature = ReadCString(head, ref pos);
                pos += 4;
                ReadCString(head, ref pos);
                string version = ReadCString(head, ref pos);
                return length + " bytes, header '" + signature + "', built with " + version;
            }
            catch (System.Exception e)
            {
                return "unreadable: " + e.Message;
            }
        }

        private static string ReadCString(byte[] data, ref int pos)
        {
            int start = pos;
            while (pos < data.Length && data[pos] != 0 && data[pos] >= 32 && data[pos] < 127)
                pos++;
            string result = System.Text.Encoding.ASCII.GetString(data, start, pos - start);
            pos++;
            return result;
        }

        // One bundle per OS; each holds the graphics APIs the game can run there
        private static string BundleFileName()
        {
            switch (Application.platform)
            {
                case RuntimePlatform.WindowsPlayer:
                    return "fishbowl-windows.bundle";
                default:
                    return null;
            }
        }
    }

    internal static class Log
    {
        private const string Prefix = "[Fishbowl] ";

        public static void Info(string message) => Debug.Log(Prefix + message);
        public static void Warning(string message) => Debug.LogWarning(Prefix + message);
        public static void Error(string message) => Debug.LogError(Prefix + message);
    }
}
