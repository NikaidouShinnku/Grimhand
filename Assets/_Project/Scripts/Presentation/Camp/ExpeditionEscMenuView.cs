using System;
using Grimhand.Content;
using Grimhand.Presentation.Audio;
using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Camp
{
    /// <summary>远征局内 ESC 菜单：RETURN / SETTINGS / FORFEIT / QUIT。</summary>
    [DisallowMultipleComponent]
    public sealed class ExpeditionEscMenuView : MonoBehaviour
    {
        [SerializeField] BattleUiIconCatalogSO uiIcons;

        bool _built;
        RectTransform _root;
        Image _backgroundImage;
        CampConfirmPromptView _forfeitConfirm;
        MenuPlateButton _forfeitButton;
        Action _onReturnToGame;
        Action _onSettings;
        Action _onForfeitConfirmed;
        Action _onQuit;

        public bool IsOpen => _root != null && _root.gameObject.activeSelf;
        public bool IsForfeitConfirmOpen => _forfeitConfirm != null && _forfeitConfirm.IsOpen;

        /// <summary>ESC：有确认框则取消（否），否则关闭菜单。</summary>
        public bool TryHandleEscape()
        {
            if (!IsOpen)
                return false;

            if (_forfeitConfirm != null && _forfeitConfirm.TryCancelViaEscape())
                return true;

            Hide();
            _onReturnToGame?.Invoke();
            return true;
        }

        public void ConfigureArt(BattleUiIconCatalogSO icons) => uiIcons = icons;

        public void Initialize(
            Action onReturnToGame,
            Action onSettings,
            Action onForfeitConfirmed,
            Action onQuit,
            BattleUiIconCatalogSO icons = null)
        {
            if (icons != null)
                uiIcons = icons;

            _onReturnToGame = onReturnToGame;
            _onSettings = onSettings;
            _onForfeitConfirmed = onForfeitConfirmed;
            _onQuit = onQuit;
            EnsureBuilt();
        }

        public void Show(Sprite layerBackground, bool allowForfeit = true)
        {
            EnsureBuilt();
            HideForfeitConfirm();
            SetForfeitEnabled(allowForfeit);
            if (_backgroundImage != null)
            {
                if (layerBackground != null)
                {
                    _backgroundImage.sprite = layerBackground;
                    _backgroundImage.color = Color.white;
                    _backgroundImage.type = Image.Type.Simple;
                    _backgroundImage.preserveAspect = false;
                }
                else
                {
                    _backgroundImage.sprite = null;
                    _backgroundImage.color = new Color(0.03f, 0.04f, 0.07f, 1f);
                }
            }

            _root.gameObject.SetActive(true);
            BringToFrontUnderCanvas();
        }

        public void Hide()
        {
            HideForfeitConfirm();
            if (_root != null)
                _root.gameObject.SetActive(false);
        }

        public void HideForfeitConfirm()
        {
            _forfeitConfirm?.Hide();
        }

        void EnsureBuilt()
        {
            if (_built)
                return;

            _built = true;
            var hostRt = GetComponent<RectTransform>();
            if (hostRt == null)
                hostRt = gameObject.AddComponent<RectTransform>();
            CampUiRuntime.StretchFull(hostRt);

            _root = CampUiRuntime.CreateRect("EscMenuRoot", transform).GetComponent<RectTransform>();
            CampUiRuntime.StretchFull(_root);

            // 独立排序层，压住战斗 HUD，只露出中间按钮。
            var overlayCanvas = _root.gameObject.GetComponent<Canvas>();
            if (overlayCanvas == null)
                overlayCanvas = _root.gameObject.AddComponent<Canvas>();
            overlayCanvas.overrideSorting = true;
            overlayCanvas.sortingOrder = 5000;
            if (_root.GetComponent<GraphicRaycaster>() == null)
                _root.gameObject.AddComponent<GraphicRaycaster>();

            _backgroundImage = CampUiRuntime.CreateImage(
                "Background", _root, new Color(0.04f, 0.05f, 0.08f, 1f));
            CampUiRuntime.StretchFull(_backgroundImage.rectTransform);
            _backgroundImage.raycastTarget = true;

            var dim = CampUiRuntime.CreateImage("Dim", _root, new Color(0f, 0f, 0f, 0.45f));
            CampUiRuntime.StretchFull(dim.rectTransform);
            dim.raycastTarget = true;

            var column = MenuPlateButton.CreateColumn(_root, new Vector2(0.5f, 0.5f), 4);
            // 先恢复战斗 HUD，再关菜单，避免出现空战场
            MenuPlateButton.Create(column, "btn_gold_wide", "返回游戏", () => _onReturnToGame?.Invoke());
            MenuPlateButton.Create(column, "btn_steel_wide", "设置", () => _onSettings?.Invoke());
            _forfeitButton = MenuPlateButton.Create(column, "btn_steel_wide", "放弃远征", ShowForfeitConfirm);
            MenuPlateButton.Create(column, "btn_ember_wide", "退出游戏", () => _onQuit?.Invoke());

            BuildForfeitConfirm();
            _root.gameObject.SetActive(false);
        }

        void BuildForfeitConfirm()
        {
            _forfeitConfirm = CampConfirmPromptView.Create(_root, uiIcons, "ForfeitConfirm");
        }

        void ShowForfeitConfirm()
        {
            if (_forfeitButton != null && !_forfeitButton.Interactable)
                return;

            if (_forfeitConfirm == null)
                return;

            _forfeitConfirm.Show(
                "放弃当前远征？",
                "经验按已攻略的层数结算，\n金币全部带回营地。\n本次远征到此结束。",
                "取消",
                "确认放弃",
                onCancel: null,
                onConfirm: () =>
                {
                    Hide();
                    _onForfeitConfirmed?.Invoke();
                });
        }

        void SetForfeitEnabled(bool enabled)
        {
            if (_forfeitButton == null)
                return;

            _forfeitButton.Interactable = enabled;
            if (!enabled)
                HideForfeitConfirm();
        }

        void BringToFrontUnderCanvas()
        {
            var t = transform;
            while (t != null)
            {
                t.SetAsLastSibling();
                if (t.parent == null || t.parent.GetComponent<Canvas>() != null)
                    break;
                t = t.parent;
            }
        }
    }
}
