using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace ImageGallery
{
    // Least recently used textures are destroyed first, everything goes when the gallery closes
    internal sealed class TextureCache
    {
        private readonly int _capacity;
        private readonly Dictionary<string, Texture2D> _textures = new Dictionary<string, Texture2D>();
        private readonly LinkedList<string> _order = new LinkedList<string>();

        public TextureCache(int capacity) => _capacity = capacity;

        public bool TryGet(string file, out Texture2D texture)
        {
            if (!_textures.TryGetValue(file, out texture)) return false;
            _order.Remove(file);
            _order.AddLast(file);
            return true;
        }

        public Texture2D Add(string file, Pixels p)
        {
            Remove(file);
            while (_textures.Count >= _capacity) Remove(_order.First.Value);

            var texture = new Texture2D(p.Width, p.Height, TextureFormat.BGRA32, false);
            var pin = GCHandle.Alloc(p.Bgra, GCHandleType.Pinned);
            texture.LoadRawTextureData(pin.AddrOfPinnedObject(), p.Bgra.Length);
            pin.Free();
            // drops the system memory copy
            texture.Apply(false, true);

            _textures.Add(file, texture);
            _order.AddLast(file);
            return texture;
        }

        public void Remove(string file)
        {
            if (!_textures.TryGetValue(file, out var texture)) return;
            Object.Destroy(texture);
            _textures.Remove(file);
            _order.Remove(file);
        }

        public void Clear()
        {
            foreach (var texture in _textures.Values) Object.Destroy(texture);
            _textures.Clear();
            _order.Clear();
        }
    }
}
