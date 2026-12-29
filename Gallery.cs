using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EFT;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ImageGallery
{
    public class Gallery : MonoBehaviour
    {
        private const int Columns = 5;
        private const int Rows = 4;
        private const int PerPage = Columns * Rows;

        private static readonly Color Backdrop = new Color(0.04f, 0.04f, 0.04f, 0.98f);
        private static readonly Color Panel = new Color(0.12f, 0.12f, 0.12f, 1f);
        private static readonly Color Hover = new Color(0.28f, 0.28f, 0.26f, 1f);
        private static readonly Color Selected = new Color(0.55f, 0.16f, 0.12f, 1f);
        private static readonly Color Ink = new Color(0.86f, 0.85f, 0.79f, 1f);

        internal static Gallery Instance;

        private sealed class Hit
        {
            public RectTransform Rect;
            public Image Back;
            public Action Click;
            public Action RightClick;
            public string File;
        }

        private sealed class Slot
        {
            public RawImage Image;
            public Vector2 Box;
            public Vector2 Origin;
        }

        private readonly List<Hit> _hits = new List<Hit>();
        // three pages of thumbnails, and the open picture with its two neighbours
        private readonly TextureCache _thumbs = new TextureCache(PerPage * 3);
        private readonly TextureCache _full = new TextureCache(3);
        private readonly Dictionary<ImageKey, Slot> _slots = new Dictionary<ImageKey, Slot>();
        private readonly HashSet<string> _selected = new HashSet<string>();
        private Loader _loader;
        private List<string> _files = new List<string>();

        private GameObject _canvas;
        private RectTransform _content;
        private TextMeshProUGUI _status;
        private TMP_FontAsset _font;
        private Task<Pixels> _copy;
        private int _page;
        private int _viewing = -1;

        public Gallery(IntPtr ptr) : base(ptr) { }

        // disabled whenever the gallery is closed, so nothing runs in raid or in the background
        private void Awake()
        {
            Instance = this;
            enabled = false;
        }

        internal void Open()
        {
            if (_canvas != null || InGameStatus.InRaid) return;
            var menu = FindObjectOfType<MenuScreen>();
            if (menu == null) return;

            enabled = true;
            _loader = new Loader();
            _font = menu._hideoutButton._headerLabel.font;
            _page = 0;
            _viewing = -1;
            _selected.Clear();
            Scan();
            var files = _files.ToArray();
            Task.Run(() => ThumbCache.Prune(files));
            BuildCanvas();
            Redraw();
        }

        internal void Close()
        {
            if (_canvas == null) return;
            _loader.Stop();
            _loader = null;
            _hits.Clear();
            _slots.Clear();
            _thumbs.Clear();
            _full.Clear();
            _selected.Clear();
            _files = new List<string>();
            Destroy(_canvas);
            _canvas = null;
            _content = null;
            _status = null;
            _font = null;
        }

        private void Scan()
        {
            var folder = new DirectoryInfo(Plugin.ScreenshotFolder);
            _files = !folder.Exists
                ? new List<string>()
                : folder.EnumerateFiles()
                    .Where(f => f.Extension.Equals(".png", StringComparison.OrdinalIgnoreCase)
                             || f.Extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .Select(f => f.FullName)
                    .ToList();
        }

        private void Update()
        {
            FinishCopy();
            if (_canvas == null)
            {
                if (_copy == null) enabled = false;
                return;
            }
            if (InGameStatus.InRaid) { Close(); return; }

            // a few uploads per frame keeps page turns smooth
            for (int i = 0; i < 4 && _loader.Done.TryDequeue(out var item); i++)
            {
                var texture = (item.Key.Full ? _full : _thumbs).Add(item.Key.File, item.Pixels);
                if (_slots.TryGetValue(item.Key, out var slot)) Show(slot, texture);
            }

            var mouse = new Vector2(Input.mousePosition.x, Input.mousePosition.y);
            Hit over = null;
            foreach (var hit in _hits)
            {
                bool inside = RectTransformUtility.RectangleContainsScreenPoint(hit.Rect, mouse);
                if (inside) over = hit;
                bool marked = hit.File != null && _selected.Contains(hit.File);
                hit.Back.color = marked ? Selected : inside ? Hover : Panel;
            }

            if (Input.GetMouseButtonDown(0)) { over?.Click?.Invoke(); return; }
            if (Input.GetMouseButtonDown(1)) { over?.RightClick?.Invoke(); return; }

            Keys(over);
        }

        private void Keys(Hit over)
        {
            bool viewing = _viewing >= 0;
            var target = viewing ? _files[_viewing] : over?.File;
            float wheel = Input.mouseScrollDelta.y;

            if (Input.GetKeyDown(KeyCode.Escape)) Back();
            else if (Input.GetKeyDown(KeyCode.LeftArrow) || wheel > 0f) Step(-1);
            else if (Input.GetKeyDown(KeyCode.RightArrow) || wheel < 0f) Step(1);
            else if (Input.GetKeyDown(KeyCode.Delete))
            {
                if (!viewing && _selected.Count > 0) Delete(_selected.ToList());
                else if (target != null) Delete(new List<string> { target });
            }
            else if (target != null && Input.GetKeyDown(KeyCode.C)
                     && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)))
                Copy(target);
        }

        private void Back()
        {
            if (_viewing < 0) { Close(); return; }
            _page = _viewing / PerPage;
            _viewing = -1;
            Redraw();
        }

        private void Step(int direction)
        {
            if (_viewing >= 0)
            {
                int next = Mathf.Clamp(_viewing + direction, 0, _files.Count - 1);
                if (next == _viewing) return;
                _viewing = next;
            }
            else
            {
                int next = Mathf.Clamp(_page + direction, 0, PageCount - 1);
                if (next == _page) return;
                _page = next;
            }
            Redraw();
        }

        private int PageCount => Math.Max(1, (_files.Count + PerPage - 1) / PerPage);

        private void Delete(List<string> files)
        {
            int removed = 0;
            foreach (var file in files)
            {
                // may already be gone if it was deleted outside the game
                if (File.Exists(file))
                {
                    var thumb = ThumbCache.PathFor(file);
                    if (!Native.Recycle(file)) continue;
                    ThumbCache.Remove(thumb);
                }
                _thumbs.Remove(file);
                _full.Remove(file);
                _files.Remove(file);
                _selected.Remove(file);
                removed++;
            }

            if (_viewing >= _files.Count) _viewing = _files.Count - 1;
            _page = Mathf.Clamp(_page, 0, PageCount - 1);
            Redraw();
            _status.text = removed == files.Count
                ? $"Moved {removed} to the Recycle Bin"
                : $"Could not delete {files.Count - removed} of {files.Count}";
        }

        private void Copy(string file)
        {
            if (_copy != null) return;
            _status.text = "Copying...";
            _copy = Task.Run(() => Native.Load(file, int.MaxValue, int.MaxValue));
        }

        // the clipboard is set on the main thread because it needs the game window
        private void FinishCopy()
        {
            if (_copy == null || !_copy.IsCompleted) return;

            bool ok = _copy.IsCompletedSuccessfully && Native.CopyToClipboard(_copy.Result);
            if (_copy.Exception != null) Plugin.Logger.LogWarning(_copy.Exception.GetBaseException().Message);
            _copy = null;
            if (_status != null) _status.text = ok ? "Copied to clipboard" : "Copy failed";
        }

        private void Redraw()
        {
            _hits.Clear();
            _slots.Clear();
            for (int i = _content.childCount - 1; i >= 0; i--)
                Destroy(_content.GetChild(i).gameObject);

            if (_viewing >= 0) DrawViewer();
            else DrawGrid();
        }

        private void DrawGrid()
        {
            Text(_content, $"SCREENSHOTS  ({_files.Count})", 40, TextAlignmentOptions.Left, 60, 30, 700, 60);
            _status = Text(_content, "Right click selects. Del deletes, Ctrl+C copies the one under the mouse.",
                18, TextAlignmentOptions.Left, 60, 92, 900, 30);

            Button("BACK", 1660, 40, 200, Close);
            Button("OPEN FOLDER", 1440, 40, 200, OpenFolder);
            Button("DELETE SELECTED", 1180, 40, 240, () =>
            {
                if (_selected.Count > 0) Delete(_selected.ToList());
                else _status.text = "Nothing selected (right click a picture)";
            });

            if (_files.Count == 0)
                Text(_content, "No screenshots in\n" + Plugin.ScreenshotFolder, 24, TextAlignmentOptions.Center, 260, 440, 1400, 100);

            var wanted = new List<ImageKey>();
            int end = Math.Min(_files.Count, (_page + 1) * PerPage);
            for (int i = _page * PerPage; i < end; i++)
            {
                int index = i;
                var file = _files[i];
                int slot = i - _page * PerPage;
                float x = 36 + slot % Columns * 372f;
                float y = 135 + slot / Columns * 215f;

                var cell = Box(_content, x, y, 360, 205, Panel);
                var picture = Picture(cell.rectTransform, 2, 2, 356, 201);
                Text(cell.rectTransform, Label(file), 14, TextAlignmentOptions.BottomRight, 0, 0, 350, 199);
                _hits.Add(new Hit
                {
                    Rect = cell.rectTransform,
                    Back = cell,
                    File = file,
                    Click = () => { _viewing = index; Redraw(); },
                    RightClick = () => { if (!_selected.Remove(file)) _selected.Add(file); }
                });
                Fill(new ImageKey(file, false), picture, new Vector2(356, 201), wanted);
            }

            Button("<", 800, 1010, 80, () => Step(-1));
            Text(_content, $"{_page + 1} / {PageCount}", 24, TextAlignmentOptions.Center, 885, 1010, 150, 46);
            Button(">", 1040, 1010, 80, () => Step(1));

            Prefetch(_files.Skip((_page + 1) * PerPage).Take(PerPage), false, wanted);
            Prefetch(_files.Skip((_page - 1) * PerPage).Take(_page > 0 ? PerPage : 0), false, wanted);
            _loader.Request(wanted);
        }

        private void DrawViewer()
        {
            if (_files.Count == 0) { _viewing = -1; DrawGrid(); return; }

            var file = _files[_viewing];
            var picture = Picture(_content, 60, 80, 1800, 900);
            Text(_content, $"{Label(file)}    {_viewing + 1} / {_files.Count}", 26, TextAlignmentOptions.Left, 60, 20, 800, 46);
            _status = Text(_content, "", 20, TextAlignmentOptions.Right, 1100, 20, 760, 46);

            Button("<", 560, 1010, 80, () => Step(-1));
            Button("COPY", 660, 1010, 180, () => Copy(file));
            Button("DELETE", 860, 1010, 180, () => Delete(new List<string> { file }));
            Button("BACK", 1060, 1010, 180, Back);
            Button(">", 1260, 1010, 80, () => Step(1));

            var wanted = new List<ImageKey>();
            Fill(new ImageKey(file, true), picture, new Vector2(1800, 900), wanted);
            Prefetch(_files.Skip(_viewing + 1).Take(1), true, wanted);
            Prefetch(_files.Skip(_viewing - 1).Take(_viewing > 0 ? 1 : 0), true, wanted);
            _loader.Request(wanted);
        }

        private void Fill(ImageKey key, RawImage image, Vector2 box, List<ImageKey> wanted)
        {
            var slot = new Slot { Image = image, Box = box, Origin = image.rectTransform.anchoredPosition };
            _slots[key] = slot;
            if ((key.Full ? _full : _thumbs).TryGet(key.File, out var texture)) Show(slot, texture);
            else wanted.Add(key);
        }

        private void Prefetch(IEnumerable<string> files, bool full, List<ImageKey> wanted)
        {
            var cache = full ? _full : _thumbs;
            foreach (var file in files)
                if (!cache.TryGet(file, out _)) wanted.Add(new ImageKey(file, full));
        }

        private static void Show(Slot slot, Texture2D texture)
        {
            float scale = Math.Min(slot.Box.x / texture.width, slot.Box.y / texture.height);
            var size = new Vector2(texture.width * scale, texture.height * scale);
            var gap = (slot.Box - size) / 2f;
            var rect = slot.Image.rectTransform;
            rect.sizeDelta = size;
            rect.anchoredPosition = slot.Origin + new Vector2(gap.x, -gap.y);
            slot.Image.texture = texture;
            slot.Image.color = Color.white;
        }

        private static string Label(string file)
        {
            // EFT names start with 2025-07-21[10-59]
            var name = Path.GetFileNameWithoutExtension(file);
            if (name.Length >= 17 && name[10] == '[' && name[16] == ']')
                return $"{name.Substring(0, 10)}  {name.Substring(11, 2)}:{name.Substring(14, 2)}";
            return File.GetLastWriteTime(file).ToString("yyyy-MM-dd  HH:mm");
        }

        private static void OpenFolder()
        {
            var folder = Plugin.ScreenshotFolder;
            if (Directory.Exists(folder))
                Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        }

        private void BuildCanvas()
        {
            _canvas = new GameObject("ImageGalleryCanvas");
            DontDestroyOnLoad(_canvas);
            var canvas = _canvas.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;
            var scaler = _canvas.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            // swallows clicks meant for the menu underneath
            _canvas.AddComponent<GraphicRaycaster>();

            var back = new GameObject("Backdrop").AddComponent<Image>();
            back.transform.SetParent(_canvas.transform, false);
            back.color = Backdrop;
            back.rectTransform.anchorMin = Vector2.zero;
            back.rectTransform.anchorMax = Vector2.one;
            back.rectTransform.sizeDelta = Vector2.zero;

            _content = new GameObject("Content").AddComponent<RectTransform>();
            _content.SetParent(_canvas.transform, false);
            _content.sizeDelta = new Vector2(1920, 1080);
        }

        // x and y are measured from the parent's top left corner
        private static void Place(RectTransform rect, RectTransform parent, float x, float y, float w, float h)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
        }

        private static Image Box(RectTransform parent, float x, float y, float w, float h, Color color)
        {
            var image = new GameObject("Box").AddComponent<Image>();
            Place(image.rectTransform, parent, x, y, w, h);
            image.color = color;
            return image;
        }

        private static RawImage Picture(RectTransform parent, float x, float y, float w, float h)
        {
            var image = new GameObject("Picture").AddComponent<RawImage>();
            Place(image.rectTransform, parent, x, y, w, h);
            image.color = Color.clear;
            image.raycastTarget = false;
            return image;
        }

        private TextMeshProUGUI Text(RectTransform parent, string value, float size, TextAlignmentOptions align,
            float x, float y, float w, float h)
        {
            var text = new GameObject("Text").AddComponent<TextMeshProUGUI>();
            Place(text.rectTransform, parent, x, y, w, h);
            text.font = _font;
            text.fontSize = size;
            text.alignment = align;
            text.color = Ink;
            text.raycastTarget = false;
            text.text = value;
            return text;
        }

        private void Button(string label, float x, float y, float width, Action click)
        {
            var box = Box(_content, x, y, width, 46, Panel);
            Text(box.rectTransform, label, 22, TextAlignmentOptions.Center, 0, 0, width, 46);
            _hits.Add(new Hit { Rect = box.rectTransform, Back = box, Click = click });
        }
    }
}
