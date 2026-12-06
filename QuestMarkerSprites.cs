using System.IO;
using UnityEngine;

namespace QuestScreenUI
{
    internal static class QuestMarkerSprites
    {
        private static Sprite? gear;
        private static Sprite? unlocks;
        private static Sprite? collector;

        internal static Sprite Gear => Get(ref gear, "gear");
        internal static Sprite Unlocks => Get(ref unlocks, "quest-unlocks");
        internal static Sprite Collector => Get(ref collector, "collector-diamond");

        private static Sprite Get(ref Sprite? sprite, string name)
        {
            if (sprite == null)
                sprite = Load(name);
            return sprite;
        }

        private static Sprite Load(string name)
        {
            using var stream = typeof(QuestMarkerSprites).Assembly.GetManifestResourceStream($"QuestScreenUI.assets.{name}.png")
                ?? throw new FileNotFoundException($"Missing embedded sprite {name}.");
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                name = name,
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            if (!ImageConversion.LoadImage(texture, bytes.ToArray(), true))
            {
                Object.Destroy(texture);
                throw new InvalidDataException($"Invalid embedded sprite {name}.");
            }

            var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }
}
