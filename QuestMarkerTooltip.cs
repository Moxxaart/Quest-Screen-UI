using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Comfort.Common;
using EFT;
using EFT.Quests;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace QuestScreenUI
{
    internal sealed class QuestMarkerTooltip : MonoBehaviour
    {
        private RectTransform root = null!;
        private RectTransform card = null!;
        private TextMeshProUGUI title = null!;
        private TextMeshProUGUI body = null!;
        private readonly List<(RectTransform Rect, TextMeshProUGUI Name, Image Portrait)> rows =
            new List<(RectTransform, TextMeshProUGUI, Image)>();
        private readonly Dictionary<string, Task<Sprite>> avatarRequests = new Dictionary<string, Task<Sprite>>();
        private QuestController controller = null!;
        private QuestRelations? relations;
        private QuestMarker? hovered;
        private int portraitRevision;

        internal bool ShowUnlocks { get; private set; }
        internal bool ShowCollector { get; private set; }
        private QuestRelations Relations => relations ??= QuestRelations.FromClient(controller.Quests);

        internal void Initialize(QuestController questController, TMP_FontAsset font, bool showUnlocks, bool showCollector,
            QuestRelations? serverRelations)
        {
            root = (RectTransform)transform;
            controller = questController;
            relations = serverRelations;
            ShowUnlocks = showUnlocks;
            ShowCollector = showCollector;
            card = QuestUi.Rect(root, "Quest marker card");
            QuestFilterSkin.Surface(card, new Color(0.035f, 0.057f, 0.070f), false, out _);
            title = QuestUi.Label(card, font, "", 16, TextAlignmentOptions.MidlineLeft, 0);
            title.color = QuestFilterSkin.ActiveBorder;
            var divider = QuestUi.Rect(card, "Title divider");
            QuestUi.Box(divider, Vector2.up, Vector2.one, new Vector2(10, -31), new Vector2(-10, -30));
            QuestUi.Background(divider, QuestFilterSkin.Border);
            body = QuestUi.Label(card, font, "", 15, TextAlignmentOptions.TopLeft, 0);
            body.enableWordWrapping = true;
            body.overflowMode = TextOverflowModes.Overflow;
            card.gameObject.SetActive(false);
        }

        internal void SetRelations(QuestRelations value)
        {
            relations = value;
            if (hovered != null)
                Hide(hovered);
        }

        internal bool HasMarker(Quest quest, bool collector) => quest is not DailyQuest && quest.Template != null &&
            (collector ? Relations.RequiredForCollector(quest.Template.Id) : Relations.HasUnlocks(quest.Template.Id));

        internal void Show(QuestMarker marker, string questId, bool collector, PointerEventData pointer)
        {
            Rect screen = root.rect;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, pointer.position, pointer.enterEventCamera,
                out var position) || screen.width < 100 || screen.height < 85)
                return;

            hovered = marker;
            int revision = ++portraitRevision;
            root.SetAsLastSibling();
            title.text = QuestLocale.Get(collector ? "marker_collector" : "marker_unlocks");
            foreach (var row in rows)
                row.Rect.gameObject.SetActive(false);
            card.gameObject.SetActive(true);
            const float inset = 12;
            const float contentTop = 37;
            const float portraitColumn = 28;
            const float rowGap = 4;
            const float namePadding = 8;
            float maxWidth = Mathf.Min(collector ? 280 : 420, screen.width - 16);
            float width = Mathf.Max(205, title.GetPreferredValues(title.text).x + inset * 2);
            float bottom = contentTop;
            if (collector)
            {
                body.gameObject.SetActive(true);
                body.text = QuestLocale.Get("marker_collector_description");
                width = Mathf.Min(maxWidth, Mathf.Max(width, body.GetPreferredValues(body.text).x + inset * 2));
                float bodyHeight = Measure(body.text, width - inset * 2);
                QuestUi.Top(body.rectTransform, inset, bottom, width - inset * 2, bodyHeight);
                bottom += bodyHeight;
            }
            else
            {
                var items = Relations.UnlockedQuests(questId)
                    .Select(quest => (quest.Trader, Name: QuestUi.LocalizedName(quest.NameKey, quest.Id)))
                    .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
                foreach (var item in items)
                    width = Mathf.Max(width, body.GetPreferredValues(item.Name).x + inset * 2 + portraitColumn + namePadding);
                width = Mathf.Min(width, maxWidth);
                float contentWidth = width - inset * 2;
                float nameWidth = contentWidth - portraitColumn - namePadding;
                int index = 0;
                float maxBottom = screen.height - 24;
                for (; index < items.Length; index++)
                {
                    var item = items[index];
                    float rowHeight = Mathf.Max(28, Measure(item.Name, nameWidth) + 8);
                    float rowTop = bottom + (index == 0 ? 0 : rowGap);
                    if (rowTop + rowHeight + (index < items.Length - 1 ? 23 : 0) > maxBottom)
                        break;

                    var row = RowAt(index);
                    QuestUi.Top(row.Rect, inset, rowTop, contentWidth, rowHeight);
                    QuestUi.Top(row.Name.rectTransform, portraitColumn, 4, nameWidth, rowHeight - 8);
                    row.Name.text = item.Name;
                    row.Portrait.sprite = null;
                    row.Portrait.enabled = false;
                    row.Rect.gameObject.SetActive(true);
                    _ = SetPortrait(row.Portrait, item.Trader, revision);
                    bottom = rowTop + rowHeight;
                }

                body.gameObject.SetActive(index < items.Length);
                if (index < items.Length)
                {
                    body.text = string.Format(QuestLocale.Get("marker_more"), items.Length - index);
                    QuestUi.Top(body.rectTransform, inset, bottom + 3, contentWidth, 20);
                    bottom += 23;
                }
            }

            float height = Mathf.Min(bottom + 8, screen.height - 16);
            QuestUi.Top(title.rectTransform, 12, 4, width - 24, 25);
            float x = position.x + 16;
            if (x + width > screen.xMax - 8)
                x = position.x - width - 12;
            x = Mathf.Clamp(x, screen.xMin + 8, screen.xMax - width - 8);
            float y = position.y - height - 18;
            if (y < screen.yMin + 8)
                y = position.y + 12;
            y = Mathf.Clamp(y, screen.yMin + 8, screen.yMax - height - 8);
            var start = new Vector2(x - screen.xMin, y - screen.yMin);
            QuestUi.Box(card, Vector2.zero, Vector2.zero, start, start + new Vector2(width, height));
        }

        private float Measure(string text, float width) =>
            Mathf.Ceil(body.GetPreferredValues(text, width, float.PositiveInfinity).y);

        private (RectTransform Rect, TextMeshProUGUI Name, Image Portrait) RowAt(int index)
        {
            if (index == rows.Count)
            {
                var rect = QuestUi.Rect(card, "Related quest");
                QuestFilterSkin.Surface(rect, new Color(0.052f, 0.071f, 0.083f), false, out var border);
                border.color = new Color(0.092f, 0.120f, 0.135f);
                var portrait = QuestUi.Rect(rect, "Trader portrait");
                var anchor = new Vector2(0, 0.5f);
                QuestUi.Box(portrait, anchor, anchor, new Vector2(3, -10), new Vector2(23, 10));
                var image = QuestUi.Background(portrait, Color.white);
                image.preserveAspect = true;
                var name = QuestUi.Label(rect, body.font, "", body.fontSize, TextAlignmentOptions.TopLeft, 0);
                name.enableWordWrapping = true;
                name.overflowMode = TextOverflowModes.Overflow;
                rows.Add((rect, name, image));
            }
            return rows[index];
        }

        private async Task SetPortrait(Image image, string trader, int revision)
        {
            if (string.IsNullOrEmpty(trader) || !Singleton<GlobalConfiguration>.Instantiated ||
                !Singleton<GlobalConfiguration>.Instance.TradersSettings.TryGetValue(trader, out var settings))
                return;
            try
            {
                if (!avatarRequests.TryGetValue(trader, out var request))
                    avatarRequests[trader] = request = settings.GetAvatar();
                var sprite = await request;
                if (image != null && portraitRevision == revision && hovered != null && sprite != null)
                {
                    image.sprite = sprite;
                    image.enabled = true;
                }
            }
            catch (Exception error)
            {
                avatarRequests.Remove(trader);
                Plugin.Report(error);
            }
        }

        internal void Hide(QuestMarker marker)
        {
            if (hovered != marker)
                return;

            hovered = null;
            card.gameObject.SetActive(false);
        }
    }

    internal sealed class QuestMarker : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal const float Width = 22;
        private QuestMarkerTooltip? tooltip;
        private bool collector;
        private string questId = "";
        private Image icon = null!;

        internal static QuestMarker Create(RectTransform header, bool collector)
        {
            var rect = QuestUi.Rect(header, collector ? "Collector quest marker" : "Quest unlock marker");
            QuestUi.Background(rect, Color.clear, true);
            var glyph = QuestUi.Rect(rect, "Marker icon");
            QuestUi.Fill(glyph, 2);
            var image = QuestUi.Background(glyph, Color.white);
            image.preserveAspect = true;
            var marker = rect.gameObject.AddComponent<QuestMarker>();
            marker.collector = collector;
            marker.icon = image;
            rect.gameObject.SetActive(false);
            return marker;
        }

        internal void Bind(string id, QuestMarkerTooltip owner)
        {
            if (tooltip != null && (tooltip != owner || questId != id))
                tooltip.Hide(this);
            tooltip = owner;
            questId = id;
            icon.sprite = collector ? QuestMarkerSprites.Collector : QuestMarkerSprites.Unlocks;
            var anchor = new Vector2(0.60f, 0.5f);
            float offset = collector ? 0 : Width;
            QuestUi.Box((RectTransform)transform, anchor, anchor,
                new Vector2(-offset - Width - 2, -11), new Vector2(-offset - 2, 11));
            gameObject.SetActive(true);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (tooltip != null)
                tooltip.Show(this, questId, collector, eventData);
        }

        public void OnPointerExit(PointerEventData eventData) => HideTooltip();

        private void OnDisable() => HideTooltip();

        private void HideTooltip()
        {
            if (tooltip != null)
                tooltip.Hide(this);
        }
    }
}
