using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NorthAdventures.Content
{
    internal static class WinterAssets
    {
        private static AssetBundle? bundle;
        private static bool tried;

        internal static T? Load<T>(string name) where T : Object
        {
            if (!tried)
            {
                tried = true;
                var resource = Application.platform == RuntimePlatform.WindowsPlayer
                    ? "northadventures_winter_windows"
                    : "northadventures_winter_linux";
                using var stream = typeof(Plugin).Assembly.GetManifestResourceStream(resource);
                if (stream != null)
                {
                    using var data = new MemoryStream();
                    stream.CopyTo(data);
                    bundle = AssetBundle.LoadFromMemory(data.ToArray());
                }
                if (!bundle) Plugin.Log.LogWarning($"Could not load {resource} on {Application.platform}. Snow shaders, the sled and Santa assets disabled.");
            }
            return bundle ? bundle!.LoadAsset<T>(name) : null;
        }
    }
}
