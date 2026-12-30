using UnityEngine;
using UnityEngine.EventSystems;

namespace Grimhand.Presentation.Battle
{
    /// <summary>卡牌本身不接收鼠标时（由外层格子处理点击），挂在外层上转发悬停。</summary>
    public sealed class CardKeywordHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        CardView _card;

        public static void Attach(GameObject target, CardView card)
        {
            if (target == null || card == null)
                return;

            var hover = target.GetComponent<CardKeywordHover>();
            if (hover == null)
                hover = target.AddComponent<CardKeywordHover>();
            hover._card = card;
            ScrollRectNavigation.WireForwarding(target);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_card != null)
                _card.ShowKeywords();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (_card != null)
                _card.HideKeywords();
        }
    }
}
