using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Comfort.Common;
using EFT;
using EFT.Quests;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace QuestScreenUI
{
    internal sealed class QuestControls : MonoBehaviour
    {
        internal const float TrayHeight = 106;
        private const float PortraitWidth = 100;
        private const float PortraitStep = 104;
        private readonly Dictionary<string, Image> traderButtons = new Dictionary<string, Image>(StringComparer.Ordinal);
        private RectTransform tools = null!;
        private RectTransform traderContent = null!;
        private RectTransform traderViewport = null!;
        private ScrollRect traderScroll = null!;
        private Button left = null!;
        private Button right = null!;
        private TraderEdgeFade fadeLeft = null!;
        private TraderEdgeFade fadeRight = null!;
        private Image all = null!;
        private TextMeshProUGUI locationLabel = null!;
        private TextMeshProUGUI statusLabel = null!;
        private RectTransform locationButton = null!;
        private RectTransform statusButton = null!;
        private Image locationBorder = null!;
        private Image statusBorder = null!;
        private TMP_InputField searchField = null!;
        private TextMeshProUGUI searchPrompt = null!;
        private Image searchBorder = null!;
        private Image searchFill = null!;
        private GameObject clearSearch = null!;
        private RectTransform searchViewport = null!;
        private RectTransform searchSettingsButton = null!;
        private Image searchSettingsBorder = null!;
        private CancellationTokenSource? avatarLifetime;
        private RectTransform? menu;
        private RectTransform? menuSource;
        private Canvas? canvas;
        private TMP_FontAsset font = null!;
        private QuestScreenView view = null!;
        private string[] locations = Array.Empty<string>();
        private EQuestStatus[] statuses = Array.Empty<EQuestStatus>();
        private string? selectedLocation;
        private EQuestStatus? selectedStatus;
        private bool searchFocused;
        private string[] traderIds = Array.Empty<string>();
        private float lastTrayWidth = -1;

        internal void Initialize(QuestScreenView view, RectTransform tabs, RectTransform tools, TMP_FontAsset font)
        {
            this.view = view;
            this.tools = tools;
            this.font = font != null ? font : TMP_Settings.defaultFontAsset;
            canvas = tools.GetComponentInParent<Canvas>()?.rootCanvas;
            BuildTraderTray(tabs);
            BuildSearch();
        }

        private void BuildTraderTray(RectTransform parent)
        {
            var bar = QuestUi.Rect(parent, "Trader tab strip");
            QuestUi.Fill(bar);
            QuestUi.Background(bar, new Color(QuestUi.Panel.r, QuestUi.Panel.g, QuestUi.Panel.b, 1));
            const float tabInset = (TrayHeight - PortraitWidth) / 2;
            var leftRect = QuestUi.Rect(bar, "Previous traders");
            QuestUi.Top(leftRect, 4, tabInset, 25, PortraitWidth);
            left = TraderArrow(leftRect, -1);

            var rightRect = QuestUi.Rect(bar, "Next traders");
            QuestUi.Box(rightRect, Vector2.one, Vector2.one,
                new Vector2(-29, -tabInset - PortraitWidth), new Vector2(-4, -tabInset));
            right = TraderArrow(rightRect, 1);

            traderViewport = QuestUi.Rect(bar, "Trader tab viewport");
            QuestUi.Box(traderViewport, Vector2.zero, Vector2.one,
                new Vector2(34, tabInset), new Vector2(-34, -tabInset));
            QuestUi.Background(traderViewport, Color.clear, true);
            traderViewport.gameObject.AddComponent<RectMask2D>();
            traderContent = QuestUi.Rect(traderViewport, "Trader tabs");
            traderContent.pivot = new Vector2(0, 0.5f);
            QuestUi.Box(traderContent, Vector2.zero, Vector2.up, Vector2.zero, Vector2.zero);
            traderContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, PortraitWidth);

            var allRect = QuestUi.Rect(traderContent, "All traders tab");
            QuestUi.Top(allRect, 0, 0, PortraitWidth, PortraitWidth);
            all = QuestUi.Button(allRect, QuestUi.Control, () => SelectTrader(null)).image;
            var allInset = QuestUi.Rect(allRect, "All traders inset");
            QuestUi.Fill(allInset, 3);
            QuestUi.Background(allInset, new Color(0.064f, 0.105f, 0.13f));
            QuestUi.Label(allInset, font, QuestLocale.Get("all_traders"), 24);
            fadeLeft = TraderEdgeFade.Create(traderViewport, false);
            fadeRight = TraderEdgeFade.Create(traderViewport, true);

            traderScroll = traderViewport.gameObject.AddComponent<ScrollRect>();
            traderScroll.viewport = traderViewport;
            traderScroll.content = traderContent;
            traderScroll.horizontal = true;
            traderScroll.vertical = false;
            traderScroll.movementType = ScrollRect.MovementType.Clamped;
            traderScroll.inertia = false;
            traderScroll.scrollSensitivity = PortraitStep;
            traderScroll.onValueChanged.AddListener(_ => UpdateTraderArrows());
        }

        private Button TraderArrow(RectTransform rect, int direction)
        {
            var button = FilterButton(rect, QuestFilterSkin.Fill, () => ScrollTraders(direction), out _);
            QuestFilterSkin.Stroke(rect, new Vector2(-2 * direction, 4), new Vector2(3 * direction, 0), 1.5f, QuestUi.TextColor);
            QuestFilterSkin.Stroke(rect, new Vector2(3 * direction, 0), new Vector2(-2 * direction, -4), 1.5f, QuestUi.TextColor);
            return button;
        }

        private void ScrollTraders(int direction)
        {
            float overflow = traderContent.rect.width - traderViewport.rect.width;
            if (overflow <= 0)
                return;
            traderScroll.horizontalNormalizedPosition = Mathf.Clamp01(
                traderScroll.horizontalNormalizedPosition + direction * (Mathf.Max(PortraitStep, traderViewport.rect.width - PortraitStep) / overflow));
        }

        private void BuildSearch()
        {
            AddCategory(QuestCategory.Locked, 0, 0.5f);
            AddCategory(QuestCategory.Completed, 0.5f, 1);

            var inputRect = QuestUi.Rect(tools, "Quest search");
            inputRect.gameObject.SetActive(false);
            PlaceFilter(inputRect, 0, 0.41f);
            searchFill = QuestFilterSkin.Surface(inputRect, QuestFilterSkin.Fill, true, out searchBorder);
            var field = searchField = inputRect.gameObject.AddComponent<TMP_InputField>();
            field.targetGraphic = searchBorder;
            field.transition = Selectable.Transition.None;
            field.characterLimit = 128;
            field.richText = false;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.customCaretColor = true;
            field.caretColor = QuestUi.TextColor;
            field.caretWidth = 2;
            field.caretBlinkRate = 0.85f;
            field.selectionColor = new Color(0.20f, 0.48f, 0.62f, 0.45f);

            var viewport = searchViewport = QuestUi.Rect(inputRect, "Search viewport");
            QuestUi.Box(viewport, Vector2.zero, Vector2.one, new Vector2(8, 1), new Vector2(-27, -1));
            viewport.gameObject.AddComponent<RectMask2D>();
            var value = QuestUi.Label(viewport, font, "", 17, TextAlignmentOptions.MidlineLeft, 2);
            value.overflowMode = TextOverflowModes.Overflow;
            value.margin = Vector4.zero;
            field.textViewport = viewport;
            field.textComponent = value;
            searchPrompt = QuestUi.Label(viewport, font, QuestLocale.Get("search_placeholder"), 16,
                TextAlignmentOptions.MidlineLeft, 2);
            searchPrompt.color = new Color(0.66f, 0.74f, 0.77f, 1);
            field.onSelect.AddListener(_ => UpdateSearchFocus(true));
            field.onDeselect.AddListener(_ => UpdateSearchFocus(false));

            var clear = QuestUi.Rect(inputRect, "Clear search");
            clearSearch = clear.gameObject;
            QuestUi.Box(clear, Vector2.right, Vector2.one, new Vector2(-47, 4), new Vector2(-27, -4));
            FilterButton(clear, QuestFilterSkin.Fill, () =>
            {
                field.SetTextWithoutNotify("");
                CloseMenu();
                view.ClearSearch();
                UpdateSearchContent();
                UpdateFilterBorders();
                field.ActivateInputField();
            }, out _);
            QuestFilterSkin.Stroke(clear, new Vector2(-3, -3), new Vector2(3, 3), 1.3f, QuestUi.TextColor);
            QuestFilterSkin.Stroke(clear, new Vector2(-3, 3), new Vector2(3, -3), 1.3f, QuestUi.TextColor);
            searchSettingsButton = QuestUi.Rect(inputRect, "Search settings");
            QuestUi.Box(searchSettingsButton, Vector2.right, Vector2.one, new Vector2(-24, 4), new Vector2(-4, -4));
            FilterButton(searchSettingsButton, QuestFilterSkin.Fill, OpenSearchSettings, out searchSettingsBorder);
            var gear = QuestUi.Rect(searchSettingsButton, "Gear");
            QuestUi.Fill(gear, 3);
            var gearImage = QuestUi.Background(gear, QuestUi.TextColor);
            gearImage.sprite = QuestMarkerSprites.Gear;
            gearImage.preserveAspect = true;
            UpdateSearchContent();
            field.onValueChanged.AddListener(text =>
            {
                CloseMenu();
                UpdateSearchContent();
                view.Search(text);
            });
            inputRect.gameObject.SetActive(true);

            locationButton = QuestUi.Rect(tools, "Location filter");
            PlaceFilter(locationButton, 0.41f, 0.705f);
            locationLabel = AddFilterButton(locationButton, OpenLocations, out locationBorder);

            statusButton = QuestUi.Rect(tools, "Status filter");
            PlaceFilter(statusButton, 0.705f, 1);
            statusLabel = AddFilterButton(statusButton, OpenStatuses, out statusBorder);
        }

        private void UpdateSearchFocus(bool focused)
        {
            searchFocused = focused;
            searchBorder.color = focused ? QuestFilterSkin.ActiveBorder : QuestFilterSkin.Border;
            searchFill.color = focused ? new Color(0.082f, 0.14f, 0.17f) : QuestFilterSkin.Fill;
            UpdateSearchContent();
        }

        private void UpdateSearchContent()
        {
            bool hasText = !string.IsNullOrEmpty(searchField.text);
            searchPrompt.gameObject.SetActive(!searchFocused && !hasText);
            clearSearch.SetActive(hasText);
            searchViewport.offsetMax = new Vector2(hasText ? -50 : -27, -1);
        }

        private void AddCategory(QuestCategory category, float start, float end)
        {
            var rect = QuestUi.Rect(tools, category.ToString());
            QuestUi.Box(rect, new Vector2(start, 1), new Vector2(end, 1), new Vector2(2, -26), new Vector2(-2, -2));
            AddToggle(rect, QuestText.CategoryName(category), view.IsHidden(category), value =>
            {
                CloseMenu();
                view.SetCategoryHidden(category, value);
            });
        }

        private void AddToggle(RectTransform rect, string caption, bool initial, Action<bool> changed)
        {
            var fill = QuestFilterSkin.Surface(rect, QuestFilterSkin.Fill, true, out var border);
            var check = QuestUi.Rect(rect, "Checkbox");
            QuestUi.Box(check, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(7, -7), new Vector2(21, 7));
            QuestFilterSkin.Surface(check, new Color(0.043f, 0.073f, 0.087f), false, out var checkBorder);
            checkBorder.color = new Color(0.35f, 0.50f, 0.56f);
            var indicator = QuestUi.Rect(check, "Checked");
            QuestUi.Fill(indicator);
            var checkedFill = QuestFilterSkin.Rounded(indicator, QuestFilterSkin.ActiveBorder);
            var mark = QuestUi.Rect(indicator, "Check mark");
            QuestUi.Fill(mark);
            var ink = new Color(0.045f, 0.095f, 0.113f);
            QuestFilterSkin.Stroke(mark, new Vector2(-3.5f, 0), new Vector2(-1, -2.5f), 1.4f, ink);
            QuestFilterSkin.Stroke(mark, new Vector2(-1.4f, -2.5f), new Vector2(4, 3), 1.4f, ink);
            mark.gameObject.SetActive(false);
            var toggle = rect.gameObject.AddComponent<Toggle>();
            toggle.graphic = checkedFill;
            toggle.toggleTransition = Toggle.ToggleTransition.None;
            QuestFilterSkin.ConfigureInteraction(toggle, border);
            toggle.SetIsOnWithoutNotify(initial);
            checkedFill.canvasRenderer.SetAlpha(initial ? 1 : 0);
            Paint(initial);
            toggle.onValueChanged.AddListener(value =>
            {
                Paint(value);
                changed(value);
            });
            var label = QuestUi.Label(rect, font, caption, 15, TextAlignmentOptions.MidlineLeft, 0);
            label.rectTransform.offsetMin = new Vector2(27, 0);
            label.rectTransform.offsetMax = new Vector2(-5, 0);
            label.enableAutoSizing = true;
            label.fontSizeMin = 11;
            label.fontSizeMax = 15;

            void Paint(bool value)
            {
                mark.gameObject.SetActive(value);
                border.color = value ? QuestFilterSkin.ActiveBorder : QuestFilterSkin.Border;
                fill.color = value ? QuestFilterSkin.ActiveFill : QuestFilterSkin.Fill;
            }
        }

        private static void PlaceFilter(RectTransform rect, float start, float end) =>
            QuestUi.Box(rect, new Vector2(start, 0), new Vector2(end, 0), new Vector2(2, 4), new Vector2(-2, 34));

        private TextMeshProUGUI AddFilterButton(RectTransform rect, Action click, out Image border)
        {
            FilterButton(rect, QuestFilterSkin.Fill, click, out border);
            var label = QuestUi.Label(rect, font, "", 16, TextAlignmentOptions.MidlineLeft, 0);
            label.rectTransform.offsetMin = new Vector2(9, 0);
            label.rectTransform.offsetMax = new Vector2(-24, 0);
            var arrow = QuestUi.Rect(rect, "Dropdown arrow");
            QuestUi.Box(arrow, Vector2.right, Vector2.one, new Vector2(-23, 0), new Vector2(-3, 0));
            QuestFilterSkin.Stroke(arrow, new Vector2(-3.5f, 1.5f), new Vector2(0, -2), 1.2f, QuestUi.TextColor);
            QuestFilterSkin.Stroke(arrow, new Vector2(0, -2), new Vector2(3.5f, 1.5f), 1.2f, QuestUi.TextColor);
            return label;
        }

        private static Button FilterButton(RectTransform rect, Color fill, Action click, out Image border)
        {
            QuestFilterSkin.Surface(rect, fill, true, out border);
            var button = rect.gameObject.AddComponent<Button>();
            QuestFilterSkin.ConfigureInteraction(button, border);
            button.onClick.AddListener(() => click());
            return button;
        }

        internal void UpdateOptions(List<Quest> quests, string? trader, string? location, EQuestStatus? status)
        {
            var ids = quests.Select(quest => quest.Template.TraderId).Where(id => !string.IsNullOrEmpty(id))
                .Distinct(StringComparer.Ordinal).OrderBy(TraderOrder.Position)
                .ThenBy(TraderName, StringComparer.CurrentCultureIgnoreCase).ToArray();
            if (!ids.SequenceEqual(traderIds))
                BuildTraderButtons(ids);

            locations = quests.Select(QuestScreenView.Location).Distinct(StringComparer.Ordinal)
                .OrderBy(LocationName, StringComparer.CurrentCultureIgnoreCase).ToArray();
            statuses = quests.Select(quest => quest.QuestStatus).Where(value => value != EQuestStatus.Success)
                .Distinct().OrderBy(value => value).ToArray();
            selectedLocation = location;
            selectedStatus = status;
            locationLabel.text = location == null ? QuestLocale.Get("filter_location") : LocationName(location);
            statusLabel.text = status == null ? QuestLocale.Get("filter_status") : QuestText.StatusName(status.Value);
            UpdateFilterBorders();
            all.color = trader == null ? QuestUi.Chosen : QuestUi.Control;
            foreach (var pair in traderButtons)
                pair.Value.color = pair.Key == trader ? QuestUi.Chosen : QuestUi.Control;
        }

        internal void ResetForMode()
        {
            searchField.SetTextWithoutNotify("");
            UpdateSearchContent();
            traderScroll.horizontalNormalizedPosition = 0;
            CloseMenu();
        }

        private void BuildTraderButtons(string[] ids)
        {
            StopAvatars();
            avatarLifetime = new CancellationTokenSource();
            foreach (var image in traderButtons.Values)
            {
                image.gameObject.SetActive(false);
                Object.Destroy(image.gameObject);
            }
            traderButtons.Clear();
            traderIds = ids;
            traderContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, ids.Length * PortraitStep + PortraitWidth);
            traderScroll.horizontalNormalizedPosition = 0;

            for (int index = 0; index < ids.Length; index++)
            {
                string id = ids[index];
                string name = TraderName(id);
                var rect = QuestUi.Rect(traderContent, "Quest trader");
                QuestUi.Top(rect, (index + 1) * PortraitStep, 0, PortraitWidth, PortraitWidth);
                traderButtons.Add(id, QuestUi.Button(rect, QuestUi.Control, () => SelectTrader(id)).image);
                var initials = QuestUi.Label(rect, font, name.Substring(0, Math.Min(name.Length, 2)), 16);
                var portrait = QuestUi.Rect(rect, "Trader portrait");
                QuestUi.Fill(portrait, 2);
                var image = QuestUi.Background(portrait, Color.white);
                image.preserveAspect = true;
                image.enabled = false;
                var tooltip = rect.gameObject.AddComponent<TraderTooltip>();
                tooltip.Caption = name;
                _ = LoadAvatar(id, image, initials, avatarLifetime.Token);
            }
            UpdateTraderArrows();
        }

        private static async Task LoadAvatar(string id, Image image, TMP_Text initials, CancellationToken cancel)
        {
            try
            {
                if (!Singleton<GlobalConfiguration>.Instantiated ||
                    !Singleton<GlobalConfiguration>.Instance.TradersSettings.TryGetValue(id, out var settings))
                    return;
                var avatar = await settings.GetAvatar();
                if (!cancel.IsCancellationRequested && avatar != null && image != null)
                {
                    image.sprite = avatar;
                    image.enabled = true;
                    initials.gameObject.SetActive(false);
                }
            }
            catch (Exception error)
            {
                if (!cancel.IsCancellationRequested)
                    Plugin.Report(error);
            }
        }

        private void UpdateTraderArrows()
        {
            bool overflowing = traderContent.rect.width > traderViewport.rect.width + 1;
            float position = traderScroll.horizontalNormalizedPosition;
            left.interactable = overflowing && position > 0.001f;
            right.interactable = overflowing && position < 0.999f;
            if (fadeLeft.gameObject.activeSelf != left.interactable)
                fadeLeft.gameObject.SetActive(left.interactable);
            if (fadeRight.gameObject.activeSelf != right.interactable)
                fadeRight.gameObject.SetActive(right.interactable);
        }

        private void SelectTrader(string? id)
        {
            CloseMenu();
            view.SetTrader(id);
        }

        private void OpenLocations()
        {
            var options = new List<(string, Action, bool)>
                { (QuestLocale.Get("all_locations"), () => view.SetLocation(null), selectedLocation == null) };
            options.AddRange(locations.Select(id =>
                (LocationName(id), (Action)(() => view.SetLocation(id)), id == selectedLocation)));
            OpenMenu(locationButton, options);
        }

        private void OpenStatuses()
        {
            var options = new List<(string, Action, bool)>
                { (QuestLocale.Get("all_statuses"), () => view.SetStatus(null), selectedStatus == null) };
            options.AddRange(statuses.Select(value =>
                (QuestText.StatusName(value), (Action)(() => view.SetStatus(value)), value == selectedStatus)));
            OpenMenu(statusButton, options);
        }

        private void OpenMenu(RectTransform source, List<(string Name, Action Select, bool Selected)> options)
        {
            const float rowSize = 29;
            const float padding = 5;
            const int maxVisible = 8;
            float height = Mathf.Min(options.Count, maxVisible) * rowSize + 2 * padding;
            float width = Mathf.Max(source.rect.width, 186);
            var popup = ToggleMenu(source, "Quest filter choices", width, height);
            if (popup == null)
                return;
            var viewport = QuestUi.Rect(popup, "Filter choice viewport");
            QuestUi.Fill(viewport, padding);
            var content = QuestUi.Rect(viewport, "Filter choices");
            QuestUi.Box(content, Vector2.up, Vector2.one, new Vector2(0, -options.Count * rowSize), Vector2.zero);

            if (options.Count > maxVisible)
            {
                viewport.gameObject.AddComponent<RectMask2D>();
                var scroll = popup.gameObject.AddComponent<ScrollRect>();
                scroll.content = content;
                scroll.viewport = viewport;
                scroll.horizontal = false;
                scroll.movementType = ScrollRect.MovementType.Clamped;
                scroll.scrollSensitivity = rowSize;
            }

            for (int index = 0; index < options.Count; index++)
            {
                var option = options[index];
                var rect = QuestUi.Rect(content, "Filter choice");
                QuestUi.Box(rect, Vector2.up, Vector2.one,
                    new Vector2(0, -(index + 1) * rowSize + 2), new Vector2(0, -index * rowSize - 1));
                var fill = QuestFilterSkin.Rounded(rect,
                    option.Selected ? QuestFilterSkin.ActiveFill : QuestFilterSkin.Fill, true);
                var button = rect.gameObject.AddComponent<Button>();
                QuestFilterSkin.ConfigureInteraction(button, fill);
                button.onClick.AddListener(() =>
                {
                    CloseMenu();
                    option.Select();
                });
                var label = QuestUi.Label(rect, font, option.Name, 16, TextAlignmentOptions.MidlineLeft, 9);
                if (option.Selected)
                    label.color = new Color(0.83f, 0.94f, 0.97f);
            }
        }

        private RectTransform? ToggleMenu(RectTransform source, string name, float width, float height)
        {
            bool wasOpen = menuSource == source;
            CloseMenu();
            if (wasOpen)
                return null;

            menuSource = source;
            menu = QuestUi.Rect(source, name);
            QuestUi.Box(menu, Vector2.right, Vector2.right, new Vector2(-width, -height - 6), new Vector2(0, -6));
            QuestFilterSkin.Surface(menu, new Color(0.04f, 0.065f, 0.078f), true, out _);
            UpdateFilterBorders();
            return menu;
        }

        private void OpenSearchSettings()
        {
            var popup = ToggleMenu(searchSettingsButton, "Quest search scope", 245, 101);
            if (popup == null)
                return;

            var title = QuestUi.Label(popup, font, QuestLocale.Get("search_settings"), 16, TextAlignmentOptions.MidlineLeft, 0);
            QuestUi.Top(title.rectTransform, 12, 3, 221, 25);
            title.color = QuestFilterSkin.ActiveBorder;
            var divider = QuestUi.Rect(popup, "Title divider");
            QuestUi.Top(divider, 9, 30, 227, 1);
            QuestUi.Background(divider, QuestFilterSkin.Border);
            AddScope(QuestSearchField.Description, "search_in_description", view.SearchDescription, 37);
            AddScope(QuestSearchField.Objectives, "search_in_objectives", view.SearchObjectives, 67);

            void AddScope(QuestSearchField field, string caption, bool enabled, float top)
            {
                var rect = QuestUi.Rect(popup, caption);
                QuestUi.Top(rect, 7, top, 231, 26);
                AddToggle(rect, QuestLocale.Get(caption), enabled, value =>
                {
                    view.SetSearchField(field, value);
                    UpdateFilterBorders();
                });
            }
        }

        private static string TraderName(string id) => QuestUi.LocalizedName(id + " Nickname", id);
        private static string LocationName(string id) => id == "any" ? QuestLocale.Get("any_location") :
            QuestUi.LocalizedName(id + " Name", id);

        private void LateUpdate()
        {
            if (searchField != null && searchFocused != searchField.isFocused)
                UpdateSearchFocus(searchField.isFocused);
            if (menu != null && (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1)))
            {
                var camera = canvas?.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas?.worldCamera;
                Vector2 pointer = Input.mousePosition;
                if (!RectTransformUtility.RectangleContainsScreenPoint(menu, pointer, camera) &&
                    !RectTransformUtility.RectangleContainsScreenPoint(menuSource, pointer, camera))
                    CloseMenu();
            }
            view?.Tick();
            if (traderViewport != null && !Mathf.Approximately(lastTrayWidth, traderViewport.rect.width))
            {
                lastTrayWidth = traderViewport.rect.width;
                UpdateTraderArrows();
            }
        }

        internal void CloseMenu()
        {
            menuSource = null;
            UpdateFilterBorders();
            if (menu == null)
                return;
            menu.gameObject.SetActive(false);
            Object.Destroy(menu.gameObject);
            menu = null;
        }

        private void UpdateFilterBorders()
        {
            if (searchSettingsBorder != null)
                searchSettingsBorder.color = view.SearchDescription || view.SearchObjectives || menuSource == searchSettingsButton
                    ? QuestFilterSkin.ActiveBorder : QuestFilterSkin.Border;
            if (locationBorder != null)
                locationBorder.color = selectedLocation != null || menuSource == locationButton
                    ? QuestFilterSkin.ActiveBorder : QuestFilterSkin.Border;
            if (statusBorder != null)
                statusBorder.color = selectedStatus != null || menuSource == statusButton
                    ? QuestFilterSkin.ActiveBorder : QuestFilterSkin.Border;
        }

        private void StopAvatars()
        {
            if (avatarLifetime == null)
                return;
            avatarLifetime.Cancel();
            avatarLifetime.Dispose();
            avatarLifetime = null;
        }

        internal void Close()
        {
            CloseMenu();
            StopAvatars();
        }

        private void OnDisable() => CloseMenu();
        private void OnDestroy() => Close();
    }

    internal sealed class TraderTooltip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal string Caption = "";
        private EFT.UI.SimpleTooltip? tooltip;

        public void OnPointerEnter(PointerEventData eventData)
        {
            tooltip = EFT.UI.ItemUiContext.Instance?.Tooltip;
            tooltip?.Show(Caption);
        }

        public void OnPointerExit(PointerEventData eventData) => Hide();

        private void OnDisable() => Hide();

        private void Hide()
        {
            if (tooltip == null)
                return;
            tooltip.Close();
            tooltip = null;
        }
    }
}
