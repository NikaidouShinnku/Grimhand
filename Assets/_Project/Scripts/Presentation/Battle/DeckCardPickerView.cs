using System;
using System.Collections.Generic;
using Grimhand.Content;
using Grimhand.Expedition;
using Grimhand.Expedition.Model;
using Grimhand.Presentation.Audio;
using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Battle
{
    /// <summary>全队卡组一览，点一张牌即选中（商店删牌用）。每名角色一行。</summary>
    [DisallowMultipleComponent]
    public sealed class DeckCardPickerView : MonoBehaviour
    {
        const float CardScale = 0.92f;
        const float RowHeight = 236f;
        const float CardGap = 8f;
        const float ListWidth = 1500f;

        static readonly Color TitleGold = new(0.95f, 0.85f, 0.55f, 1f);
        static readonly Color Muted = new(0.75f, 0.72f, 0.68f, 1f);

        RectTransform _root;
        RectTransform _rows;
        Text _title;
        Text _hint;
        Button _confirm;
        Text _confirmLabel;
        Action _onCancel;
        CardView _selectedView;
        string _selectedMember = "";
        string _selectedKey = "";
        Action<string, string> _onConfirm;
        BattleUiIconCatalogSO _icons;

        public bool IsOpen => _root != null && _root.gameObject.activeSelf;

        public static DeckCardPickerView Create(Transform parent, BattleUiIconCatalogSO icons)
        {
            var go = new GameObject("DeckCardPicker", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<DeckCardPickerView>();
            view._icons = icons;
            view.Build(go);
            return view;
        }

        void Build(GameObject go)
        {
            _root = go.GetComponent<RectTransform>();
            Stretch(_root, Vector2.zero, Vector2.one);
            go.GetComponent<Image>().color = new Color(0.03f, 0.02f, 0.04f, 0.985f);

            _title = CreateText(_root, 32, TitleGold);
            Stretch(_title.rectTransform, new Vector2(0.1f, 0.925f), new Vector2(0.9f, 0.985f));
            _hint = CreateText(_root, 18, Muted);
            Stretch(_hint.rectTransform, new Vector2(0.1f, 0.885f), new Vector2(0.9f, 0.925f));

            var rowsGo = new GameObject("Rows", typeof(RectTransform));
            rowsGo.transform.SetParent(_root, false);
            _rows = rowsGo.GetComponent<RectTransform>();
            Stretch(_rows, new Vector2(0f, 0.13f), new Vector2(1f, 0.88f));

            CreateButton("返回", -190f, _icons != null ? _icons.UiButton3 : null, () =>
            {
                Hide();
                _onCancel?.Invoke();
            }, out _);
            _confirm = CreateButton("移除", 190f, _icons != null ? _icons.UiButton2 : null, () =>
            {
                if (string.IsNullOrEmpty(_selectedKey))
                    return;

                Hide();
                _onConfirm?.Invoke(_selectedMember, _selectedKey);
            }, out _confirmLabel);
            go.SetActive(false);
        }

        public void Hide()
        {
            if (_root != null)
                _root.gameObject.SetActive(false);
        }

        public void Show(
            string title,
            string hint,
            string confirmLabel,
            ExpeditionEngine engine,
            Func<string, bool> canPickFromMember,
            CardView cardPrefab,
            CardVisualCatalogSO cardCatalog,
            CharacterVisualCatalogSO characterVisuals,
            Dictionary<string, CardDefinitionSO> definitions,
            Action<string, string> onConfirm,
            Action onCancel)
        {
            _title.text = title;
            _hint.text = hint;
            _confirmLabel.text = confirmLabel;
            _onConfirm = onConfirm;
            _onCancel = onCancel;
            Select(null, "", "");
            for (var i = _rows.childCount - 1; i >= 0; i--)
                Destroy(_rows.GetChild(i).gameObject);

            _root.gameObject.SetActive(true);
            _root.SetAsLastSibling();

            var party = engine.Run.Party;
            for (var row = 0; row < party.Count; row++)
            {
                var member = party[row];
                var y = (party.Count - 1) * RowHeight * 0.5f - row * RowHeight;
                var allowed = canPickFromMember == null || canPickFromMember(member.CharacterDefinitionId);
                BuildRow(member, y, allowed, engine.Config, cardPrefab, cardCatalog, characterVisuals, definitions);
            }
        }

        void BuildRow(
            PartyMemberSnapshot member,
            float y,
            bool allowed,
            ExpeditionConfig config,
            CardView cardPrefab,
            CardVisualCatalogSO cardCatalog,
            CharacterVisualCatalogSO characterVisuals,
            Dictionary<string, CardDefinitionSO> definitions)
        {
            var entries = ExpeditionRunDeckCatalog.CollectMemberDeckEntries(config, member);
            var cardWidth = CardPortraitLayout.CardWidth * CardScale;
            var step = Mathf.Min(cardWidth + CardGap, ListWidth / Mathf.Max(1, entries.Count));

            var name = CreateText(_rows, 20, allowed ? TitleGold : Muted);
            name.text = $"{member.DisplayName}\n{entries.Count} 张";
            var nameRt = name.rectTransform;
            nameRt.anchorMin = nameRt.anchorMax = new Vector2(0f, 0.5f);
            nameRt.pivot = new Vector2(0f, 0.5f);
            nameRt.sizeDelta = new Vector2(130f, 80f);
            nameRt.anchoredPosition = new Vector2(150f, y);

            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                var holder = new GameObject("Card", typeof(RectTransform)).GetComponent<RectTransform>();
                holder.SetParent(_rows, false);
                holder.anchorMin = holder.anchorMax = holder.pivot = new Vector2(0.5f, 0.5f);
                holder.sizeDelta = new Vector2(cardWidth, CardPortraitLayout.CardHeight * CardScale);
                holder.anchoredPosition = new Vector2(90f + (i - (entries.Count - 1) * 0.5f) * step, y);

                var view = Instantiate(cardPrefab, holder);
                CardView.ApplyHandPresentationScaleCentered(view, CardScale);
                definitions.TryGetValue(entry.Template.DefinitionId, out var definition);
                var preview = CardVisualResolver.CreatePreviewInstanceFromTemplate(entry.Template, definition);
                preview.InstanceId = i + 1;
                view.BindWithCard(
                    preview,
                    CardVisualResolver.Resolve(preview, cardCatalog, characterVisuals, definitions),
                    selected: false,
                    polluted: false,
                    interactable: allowed,
                    orderBadge: "",
                    BattleUiFormatters.BuildCardStatsLinePreview(preview, definitions),
                    uiIcons: _icons,
                    characterVisuals: characterVisuals,
                    onClick: _ =>
                    {
                        GameAudioService.Instance?.PlayBattleCardSelect();
                        Select(view, member.CharacterDefinitionId, entry.Key);
                    },
                    onHoverEnter: null,
                    onHoverExit: null);
            }
        }

        void Select(CardView view, string memberId, string key)
        {
            if (_selectedView != null)
                _selectedView.SetSelected(false);

            _selectedView = view;
            _selectedMember = memberId;
            _selectedKey = key;
            if (view != null)
                view.SetSelected(true);
            if (_confirm != null)
            {
                _confirm.interactable = !string.IsNullOrEmpty(key);
                _confirm.GetComponent<CanvasGroup>().alpha = _confirm.interactable ? 1f : 0.45f;
            }
        }

        Button CreateButton(string label, float x, Sprite sprite, Action onClick, out Text text)
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(CanvasGroup));
            go.transform.SetParent(_root, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(300f, 92f);
            rt.anchoredPosition = new Vector2(x, 26f);
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.color = sprite != null ? Color.white : new Color(0.2f, 0.17f, 0.22f, 1f);
            var button = go.GetComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => onClick?.Invoke());
            UiAudioHooks.WireButton(button);
            text = CreateText(rt, 22, Color.white);
            Stretch(text.rectTransform, Vector2.zero, Vector2.one);
            text.text = label;
            return button;
        }

        static Text CreateText(Transform parent, int size, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
            text.raycastTarget = false;
            return text;
        }

        static void Stretch(RectTransform rt, Vector2 min, Vector2 max)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
