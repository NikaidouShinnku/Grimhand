using System.Collections.Generic;
using Grimhand.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Localization
{
    /// <summary>
    /// 全局界面本地化：英文模式下，在每帧渲染前把界面上的中文换成译文，并处理带文字的底图。
    /// 界面代码照常写中文即可；切回中文时恢复原文。
    /// </summary>
    [DefaultExecutionOrder(32000)]
    public sealed class UiLocalizer : MonoBehaviour
    {
        const int ArtScanInterval = 6;

        sealed class TextEntry
        {
            public Text Text;
            public string Source;
            public string Shown;
            public bool BestFit;
            public int MinSize;
            public int MaxSize;
            public HorizontalWrapMode Horizontal;
            public VerticalWrapMode Vertical;
            public bool FitApplied;
        }

        struct ArtPatch
        {
            public string Sprite;
            public Rect Pixels;
        }

        readonly Dictionary<int, TextEntry> _entries = new();
        readonly List<int> _dead = new();
        readonly Dictionary<string, List<ArtPatch>> _patches = new();
        readonly Dictionary<int, GameObject> _patchRoots = new();
        readonly Dictionary<string, Sprite> _artCache = new();
        int _frame;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            var go = new GameObject("UiLocalizer");
            DontDestroyOnLoad(go);
            go.AddComponent<UiLocalizer>();
        }

        void Awake()
        {
            LoadManifest();
            GameLanguage.Changed += OnLanguageChanged;
        }

        void OnDestroy() => GameLanguage.Changed -= OnLanguageChanged;

        void OnLanguageChanged()
        {
            if (!GameLanguage.IsEnglish)
                RestoreChinese();
            ScanArt();
        }

        void LateUpdate()
        {
            _frame++;
            if (_frame % ArtScanInterval == 1)
                ScanArt();

            var english = GameLanguage.IsEnglish;
            var texts = FindObjectsByType<Text>(FindObjectsSortMode.None);
            foreach (var text in texts)
            {
                if (english)
                    Localize(text);
                UiFonts.Apply(text);
            }

            if (!english)
                return;

            if (_frame % 600 == 0)
                Prune();
        }

        void Localize(Text text)
        {
            var current = text.text;
            if (string.IsNullOrEmpty(current))
                return;

            var id = text.GetInstanceID();
            if (_entries.TryGetValue(id, out var entry) && ReferenceEquals(entry.Shown, current))
                return;

            if (entry != null && entry.Shown == current)
                return;

            if (!TextTranslator.ContainsSource(current))
                return;

            if (entry == null)
            {
                if (text.GetComponent<KeepOriginalText>() != null)
                    return;

                entry = new TextEntry
                {
                    Text = text,
                    BestFit = text.resizeTextForBestFit,
                    MinSize = text.resizeTextMinSize,
                    MaxSize = text.resizeTextMaxSize,
                    Horizontal = text.horizontalOverflow,
                    Vertical = text.verticalOverflow
                };
                _entries[id] = entry;
            }

            entry.Source = current;
            entry.Shown = GameLanguage.Translator.Translate(current);
            text.text = entry.Shown;
            Fit(entry);
        }

        /// <summary>英文通常比中文长：固定大小的文本框允许自动缩小字号，不挤出框外。</summary>
        static void Fit(TextEntry entry)
        {
            var text = entry.Text;
            if (entry.BestFit)
            {
                text.resizeTextMinSize = Mathf.Max(8, Mathf.RoundToInt(entry.MinSize * 0.85f));
                entry.FitApplied = true;
                return;
            }

            if (text.GetComponent<ContentSizeFitter>() != null)
                return;

            var rect = text.rectTransform.rect;
            if (rect.width < 24f || rect.height < text.fontSize * 0.9f)
                return;

            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true;
            text.resizeTextMaxSize = text.fontSize;
            text.resizeTextMinSize = Mathf.Max(8, Mathf.RoundToInt(text.fontSize * 0.55f));
            entry.FitApplied = true;
        }

        void RestoreChinese()
        {
            foreach (var entry in _entries.Values)
            {
                var text = entry.Text;
                if (text == null)
                    continue;

                if (text.text == entry.Shown)
                    text.text = entry.Source;
                if (!entry.FitApplied)
                    continue;

                text.resizeTextForBestFit = entry.BestFit;
                text.resizeTextMinSize = entry.MinSize;
                text.resizeTextMaxSize = entry.MaxSize;
                text.horizontalOverflow = entry.Horizontal;
                text.verticalOverflow = entry.Vertical;
            }

            _entries.Clear();
        }

        void Prune()
        {
            _dead.Clear();
            foreach (var pair in _entries)
            {
                if (pair.Value.Text == null)
                    _dead.Add(pair.Key);
            }

            foreach (var id in _dead)
                _entries.Remove(id);
        }

        // ---------- 带文字的美术 ----------

        void LoadManifest()
        {
            var manifest = Resources.Load<TextAsset>("Localization/art_manifest");
            if (manifest == null)
                return;

            foreach (var line in manifest.text.Split('\n'))
            {
                var cells = line.Trim().Split('\t');
                if (cells.Length < 6)
                    continue;

                if (!_patches.TryGetValue(cells[0], out var list))
                    _patches[cells[0]] = list = new List<ArtPatch>();
                list.Add(new ArtPatch
                {
                    Sprite = cells[1],
                    Pixels = new Rect(int.Parse(cells[2]), int.Parse(cells[3]), int.Parse(cells[4]), int.Parse(cells[5]))
                });
            }
        }

        void ScanArt()
        {
            foreach (var image in FindObjectsByType<Image>(FindObjectsSortMode.None))
            {
                var sprite = image.sprite;
                if (sprite == null || sprite.texture == null)
                    continue;

                var textureName = sprite.texture.name;
                if (textureName is "gamemenu" or "escmenu")
                    ApplyMenuButton(image, sprite.name);
                else if (_patches.TryGetValue(textureName, out var patches))
                    ApplyPatches(image, sprite, patches);
            }
        }

        /// <summary>开始菜单 / 暂停菜单的按钮原图是英文，中文模式换成中文版。</summary>
        void ApplyMenuButton(Image image, string spriteName)
        {
            var underscore = spriteName.LastIndexOf('_');
            if (underscore < 0)
                return;

            var prefix = spriteName.StartsWith("esc") ? "esc_zh" : "menu_zh";
            var chinese = GameLanguage.IsEnglish ? null : LoadArt(prefix + spriteName.Substring(underscore));
            if (image.overrideSprite != (chinese != null ? chinese : image.sprite))
                image.overrideSprite = chinese;
        }

        void ApplyPatches(Image image, Sprite sprite, List<ArtPatch> patches)
        {
            var id = image.GetInstanceID();
            _patchRoots.TryGetValue(id, out var root);
            if (root == null)
            {
                if (!GameLanguage.IsEnglish)
                    return;

                root = BuildPatches(image, sprite, patches);
                _patchRoots[id] = root;
            }

            if (root.activeSelf != GameLanguage.IsEnglish)
                root.SetActive(GameLanguage.IsEnglish);
            if (root.transform.GetSiblingIndex() != 0)
                root.transform.SetAsFirstSibling();
        }

        GameObject BuildPatches(Image image, Sprite sprite, List<ArtPatch> patches)
        {
            var root = new GameObject("EnglishArt", typeof(RectTransform), typeof(LayoutElement));
            root.transform.SetParent(image.transform, false);
            root.GetComponent<LayoutElement>().ignoreLayout = true;
            Anchor(root.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);
            var frame = sprite.rect;
            var scale = sprite.texture.width / Mathf.Max(1f, SourceWidth(sprite.texture.name, sprite.texture.width));
            foreach (var patch in patches)
            {
                var art = LoadArt(patch.Sprite);
                if (art == null)
                    continue;

                var go = new GameObject(patch.Sprite, typeof(RectTransform), typeof(Image));
                go.transform.SetParent(root.transform, false);
                var patchImage = go.GetComponent<Image>();
                patchImage.sprite = art;
                patchImage.raycastTarget = false;
                patchImage.color = image.color;
                Anchor(
                    go.GetComponent<RectTransform>(),
                    new Vector2(
                        (patch.Pixels.xMin * scale - frame.xMin) / frame.width,
                        (patch.Pixels.yMin * scale - frame.yMin) / frame.height),
                    new Vector2(
                        (patch.Pixels.xMax * scale - frame.xMin) / frame.width,
                        (patch.Pixels.yMax * scale - frame.yMin) / frame.height));
            }

            return root;
        }

        /// <summary>底图导入时可能被缩小；补丁坐标按原图像素记录，这里换算比例。</summary>
        static float SourceWidth(string textureName, int importedWidth) =>
            textureName switch
            {
                "军营角色选择概念图-模板" or "卡牌遗物角色详情概念图-模板" => 1402f,
                "局内流浪商人概念图-模板" => 1619f,
                "局内祭坛1级UI概念图-模板" => 1537f,
                "营地商店概念图-模板" => 1670f,
                "" => importedWidth,
                _ => 1672f
            };

        Sprite LoadArt(string name)
        {
            if (_artCache.TryGetValue(name, out var sprite) && sprite != null)
                return sprite;

            sprite = Resources.Load<Sprite>("Localization/Art/" + name);
            _artCache[name] = sprite;
            return sprite;
        }

        static void Anchor(RectTransform rt, Vector2 min, Vector2 max)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
