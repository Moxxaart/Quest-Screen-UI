using System;
using System.Linq;
using EFT.Quests;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QuestScreenUI
{
    internal sealed class CompactQuestRow : MonoBehaviour
    {
        internal const float Height = 38;
        [SerializeField] private NotesTask row = null!;
        [SerializeField] private RectTransform headerContent = null!;
        [SerializeField] private Image background = null!;
        [SerializeField] private QuestLocationTooltip locationTooltip = null!;
        private QuestMarker? unlockMarker;
        private QuestMarker? collectorMarker;
        private Color statusTint;
        private Color statusTextTint;
        private bool bound;
        internal Quest? BoundQuest { get; private set; }

        internal static CompactQuestRow Create(NotesTask row, bool parentControlsHeight)
        {
            var root = row.RectTransform;
            var original = Enumerable.Range(0, root.childCount).Select(root.GetChild).ToArray();
            var toggle = row.GetComponent<Toggle>();
            if (toggle == null || row._progressView == null || row._taskLabel == null || row._favoriteButton == null)
                throw new InvalidOperationException("The native quest row template has an unexpected layout.");

            var style = row.gameObject.AddComponent<CompactQuestRow>();
            style.row = row;
            var legacy = QuestUi.Rect(root, "Original quest header elements");
            legacy.gameObject.SetActive(false);

            // Debug Tooltip binds its hover trigger to this direct child.
            var header = QuestUi.Rect(root, "TaskShortInfo");
            style.headerContent = QuestUi.Rect(header, "Quest header content");
            QuestUi.Fill(style.headerContent);
            var image = style.background = QuestUi.Background(style.headerContent, QuestUi.Control, true);
            row._backgroundImages.Add(image);
            toggle.targetGraphic = image;
            foreach (Transform child in original)
                child.SetParent(legacy, false);

            var headerSize = header.gameObject.AddComponent<LayoutElement>();
            headerSize.minHeight = Height;
            headerSize.preferredHeight = Height;
            var rootLayout = root.GetComponent<VerticalLayoutGroup>() ?? root.gameObject.AddComponent<VerticalLayoutGroup>();
            rootLayout.enabled = true;
            rootLayout.padding = new RectOffset();
            rootLayout.spacing = 0;
            rootLayout.childControlWidth = true;
            rootLayout.childForceExpandWidth = true;
            rootLayout.childControlHeight = true;
            rootLayout.childForceExpandHeight = false;
            rootLayout.childAlignment = TextAnchor.UpperLeft;
            rootLayout.reverseArrangement = false;

            if (root.TryGetComponent<LayoutElement>(out var oldSize))
                oldSize.enabled = false;
            var fitter = root.GetComponent<ContentSizeFitter>();
            if (fitter != null || !parentControlsHeight)
            {
                fitter ??= root.gameObject.AddComponent<ContentSizeFitter>();
                fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
                fitter.verticalFit = parentControlsHeight
                    ? ContentSizeFitter.FitMode.Unconstrained : ContentSizeFitter.FitMode.PreferredSize;
            }
            root.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Height);

            style.PlaceProgress();
            style.locationTooltip = row._locationLabel.gameObject.AddComponent<QuestLocationTooltip>();
            style.SetTraderColumn(true);
            return style;
        }

        internal void SetTraderColumn(bool showTrader)
        {
            Put(row._favoriteButton.RectTransform, headerContent, 0, 0, 3, 24, 5);
            row._traderAvatar.gameObject.SetActive(showTrader);
            Put(row._traderAvatar.rectTransform, headerContent, 0.025f, 0.075f, 3, -5, 4);
            Put(row._typeIcon.rectTransform, headerContent, showTrader ? 0.075f : 0.025f, showTrader ? 0.13f : 0.08f, 8, -8, 9);
            row._typeIcon.preserveAspect = true;
            row._traderAvatar.preserveAspect = true;
            PutText(row._taskLabel, showTrader ? 0.13f : 0.08f, 0.60f, TextAlignmentOptions.MidlineLeft);
            PutText(row._locationLabel, 0.60f, 0.73f, TextAlignmentOptions.Center);
            row._locationLabel.raycastTarget = true;
            Put(row._statusBackground.rectTransform, headerContent, 0.73f, 0.86f, 2, -2, 1);
            PutText(row._statusLabel, 0.73f, 0.86f, TextAlignmentOptions.Center);
            if (row._timerLabel != null)
            {
                PutText(row._timerLabel, 0.52f, 0.60f, TextAlignmentOptions.MidlineRight);
                row._timerLabel.gameObject.SetActive(false);
            }
        }

        internal void Refresh(Quest quest, QuestMarkerTooltip? markers)
        {
            if (row == null)
                return;

            if (!ReferenceEquals(BoundQuest, quest))
                locationTooltip.Hide();
            BoundQuest = quest;
            var percent = row._progressView._percentages;
            if (!string.IsNullOrEmpty(percent.text) && char.IsDigit(percent.text[percent.text.Length - 1]))
                percent.text += "%";
            if (QuestText.UsesPreview(quest.QuestStatus))
            {
                row._statusLabel.text = QuestText.StatusName(quest.QuestStatus);
                row._statusLabel.color = QuestUi.TextColor;
            }
            statusTint = row._statusBackground.color;
            statusTextTint = row._statusLabel.color;
            bound = true;
            RefreshMarkers(quest, markers);
        }

        internal void RefreshMarkers(Quest quest, QuestMarkerTooltip? markers)
        {
            bool hasCollector = BindMarker(ref collectorMarker, quest, markers, true);
            bool hasUnlocks = BindMarker(ref unlockMarker, quest, markers, false);
            float markerWidth = hasUnlocks ? 2 * QuestMarker.Width : hasCollector ? QuestMarker.Width : 0;
            bool active = quest is DailyQuest daily && daily.NeedCountdown;
            if (row._timerLabel != null)
                row._timerLabel.gameObject.SetActive(active);
            var rect = row._taskLabel.rectTransform;
            rect.anchorMax = new Vector2(active ? 0.52f : 0.60f, 1);
            rect.offsetMax = new Vector2(-5 - markerWidth, -1);
        }

        private bool BindMarker(ref QuestMarker? marker, Quest quest, QuestMarkerTooltip? tooltip, bool collector)
        {
            bool enabled = tooltip != null && (collector ? tooltip.ShowCollector : tooltip.ShowUnlocks);
            if (!enabled || !tooltip!.HasMarker(quest, collector))
            {
                if (marker != null)
                    marker.gameObject.SetActive(false);
                return false;
            }

            if (marker == null)
                marker = QuestMarker.Create(headerContent, collector);
            marker.Bind(quest.Template.Id, tooltip);
            return true;
        }

        internal void SetSelected(bool selected)
        {
            if (!bound)
                return;
            row._statusBackground.color = selected ? new Color(0.08f, 0.15f, 0.19f) : statusTint;
            row._statusLabel.color = selected ? Color.Lerp(statusTextTint, QuestUi.TextColor, 0.35f) : statusTextTint;
            if (!selected)
            {
                QuestUi.Fill(headerContent);
                return;
            }

            background.color = new Color(0.18f, 0.22f, 0.24f);
            row._taskLabel.color = QuestUi.TextColor;
            row._locationLabel.color = QuestUi.TextColor;
            row._progressView._percentages.color = QuestUi.TextColor;
            if (row._timerLabel != null)
                row._timerLabel.color = QuestUi.TextColor;
        }

        internal void AlignHeader(RectTransform description) => QuestUi.MatchHorizontalEdges(headerContent, description);

        private void PlaceProgress()
        {
            QuestProgressView progress = row._progressView;
            var root = progress.RectTransform;
            Put(root, headerContent, 0.86f, 1, 5, -9, 3);
            foreach (var layout in root.GetComponents<LayoutGroup>())
                layout.enabled = false;
            if (root.TryGetComponent<ContentSizeFitter>(out var fitter))
                fitter.enabled = false;
            var children = Enumerable.Range(0, root.childCount).Select(root.GetChild).ToArray();
            var legacy = QuestUi.Rect(root, "Original progress elements");
            legacy.gameObject.SetActive(false);
            foreach (var child in children)
                child.SetParent(legacy, false);
            var rail = QuestUi.Rect(root, "Progress track");
            QuestUi.Box(rail, new Vector2(0, 0.5f), new Vector2(0.69f, 0.5f), new Vector2(3, -4), new Vector2(-3, 4));
            QuestUi.Background(rail, new Color(0.022f, 0.03f, 0.034f, 0.9f));
            rail.SetAsLastSibling();
            var fill = progress._progress.rectTransform;
            fill.SetParent(rail, false);
            QuestUi.Fill(fill, 1);
            var percent = progress._percentages;
            Put(percent.rectTransform, root, 0.69f, 1, 0, -1, 0);
            FitText(percent, TextAlignmentOptions.MidlineRight);
        }

        private void PutText(TMP_Text text, float left, float right, TextAlignmentOptions alignment)
        {
            Put(text.rectTransform, headerContent, left, right, 5, -5, 1);
            FitText(text, alignment);
        }

        private static void FitText(TMP_Text text, TextAlignmentOptions alignment)
        {
            text.alignment = alignment;
            text.enableWordWrapping = false;
            text.enableAutoSizing = true;
            text.fontSizeMin = 12;
            text.fontSizeMax = 17;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.raycastTarget = false;
        }

        private static void Put(RectTransform rect, RectTransform parent, float left, float right,
            float leftInset, float rightInset, float verticalInset)
        {
            rect.SetParent(parent, false);
            rect.localScale = Vector3.one;
            QuestUi.Box(rect, new Vector2(left, 0), new Vector2(right, 1),
                new Vector2(leftInset, verticalInset), new Vector2(rightInset, -verticalInset));
        }
    }
}
