using System.Collections.Generic;
using System.Linq;
using EFT.Quests;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QuestScreenUI
{
    internal sealed class QuestPreview : MonoBehaviour
    {
        private readonly List<GameObject> hidden = new List<GameObject>();
        private TextMeshProUGUI? text;
        private LayoutElement? size;
        private RectTransform? rowRect;
        private ContentSizeFitter? fitter;
        private ContentSizeFitter.FitMode previousFit;
        private float measuredWidth;
        private bool measureAfterLayout;

        internal void Show(NotesTaskDescriptionShort details, NotesTask row, Quest quest)
        {
            Restore();
            var root = details.RectTransform;
            rowRect = row.RectTransform;
            fitter = root.GetComponent<ContentSizeFitter>();
            if (fitter != null)
            {
                previousFit = fitter.verticalFit;
                fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
            }
            foreach (Transform child in root)
            {
                if (!child.gameObject.activeSelf)
                    continue;
                hidden.Add(child.gameObject);
                child.gameObject.SetActive(false);
            }

            if (text == null)
            {
                text = QuestUi.Label(root, row._taskLabel.font, "", 17, TextAlignmentOptions.TopLeft);
                QuestUi.IgnoreLayout(text.rectTransform);
                QuestUi.Fill(text.rectTransform, 10);
                text.enableWordWrapping = true;
                text.overflowMode = TextOverflowModes.Overflow;
                size = root.gameObject.AddComponent<LayoutElement>();
                size.layoutPriority = 10;
            }
            var paragraphs = new List<string> { quest.Description };
            AddSection(paragraphs, quest, EQuestStatus.AvailableForStart, "quest_requirements");
            AddSection(paragraphs, quest, EQuestStatus.AvailableForFinish, "quest_objectives");
            text.text = string.Join("\n\n", paragraphs.Where(line => !string.IsNullOrWhiteSpace(line)));
            size!.enabled = true;
            text.gameObject.SetActive(true);
            details.gameObject.SetActive(true);
            Measure(Mathf.Max(100, rowRect.rect.width - 20));
            measureAfterLayout = true;
        }

        private void LateUpdate()
        {
            if (text == null || size == null || rowRect == null || !size.enabled)
                return;
            float width = text.rectTransform.rect.width;
            if (width <= 0 || (!measureAfterLayout && Mathf.Abs(measuredWidth - width) < 0.5f))
                return;
            Measure(width);
            measureAfterLayout = false;
        }

        private void Measure(float width)
        {
            measuredWidth = width;
            float height = Mathf.Ceil(text!.GetPreferredValues(text.text, width, float.PositiveInfinity).y) + 20;
            if (Mathf.Approximately(size!.preferredHeight, height) && Mathf.Approximately(size.minHeight, height))
                return;
            size.minHeight = size.preferredHeight = height;
            LayoutRebuilder.MarkLayoutForRebuild(rowRect!);
        }

        internal void Restore()
        {
            rowRect = null;
            if (fitter != null)
                fitter.verticalFit = previousFit;
            fitter = null;
            if (text != null)
                text.gameObject.SetActive(false);
            if (size != null)
                size.enabled = false;
            foreach (var child in hidden)
                if (child != null)
                    child.SetActive(true);
            hidden.Clear();
        }

        private static void AddSection(List<string> paragraphs, Quest quest, EQuestStatus phase, string caption)
        {
            string lines = string.Join("\n", QuestText.DescribeConditions(quest, phase));
            if (lines.Length > 0)
                paragraphs.Add(QuestLocale.Get(caption) + "\n" + lines);
        }
    }
}
