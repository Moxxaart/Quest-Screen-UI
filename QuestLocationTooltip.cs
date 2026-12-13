using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace QuestScreenUI
{
    internal sealed class QuestLocationTooltip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private SimpleTooltip? tooltip;

        public void OnPointerEnter(PointerEventData eventData)
        {
            var label = GetComponent<TMP_Text>();
            if (label == null || string.IsNullOrWhiteSpace(label.text))
                return;

            label.ForceMeshUpdate();
            if (!label.isTextTruncated && !label.isTextOverflowing)
                return;

            tooltip = ItemUiContext.Instance?.Tooltip;
            tooltip?.Show(label.text, maxWidth: 420f);
        }

        public void OnPointerExit(PointerEventData eventData) => Hide();

        private void OnDisable() => Hide();

        internal void Hide()
        {
            if (tooltip != null)
                tooltip.Close();
            tooltip = null;
        }
    }
}
