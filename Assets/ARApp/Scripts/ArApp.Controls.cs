using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RungChuongVang
{
    public sealed partial class ArApp
    {
        private AgeWheel ageWheel;
        private UiShape allPill, unreadPill;
        private Text allLabel, unreadLabel;
        private readonly List<MailRow> mailRows = new();

        private sealed class MailRow
        {
            public RectTransform root;
            public UiShape face;
            public Graphic shadow, dot;
            public Text title;
        }
        private readonly List<Selectable> noticeControls = new();
        private static readonly Color Gold = new Color32(255, 214, 111, 255);
        private static readonly Color Pale = new Color32(230, 239, 203, 255);
        private static readonly Color Warning = new Color32(161, 68, 50, 255);

        private static readonly Color FieldGreen = new Color32(146, 180, 69, 255);
        private static readonly Color FieldInk = new Color32(49, 63, 15, 255);
        private static readonly Color SettingsShadow = new Color32(227, 207, 163, 255);

        private RectTransform BuildTextButton(RectTransform parent, string name, Rect box, string style, string title, float size)
        {
            RectTransform control = Place(parent, name, box);
            Rect face = new Rect(0, 0, box.width, box.height);
            Color textColor = FieldGreen;
            if (style != "plain")
            {
                bool outlined = style == "outline";
                float radius = 20 * box.height / 56;
                face.height = box.height * 6 / 7;
                Rect shadow = new Rect(0, box.height - face.height, box.width, face.height);
                Shape(control, "Bóng", shadow, outlined ? Green : FieldGreen, radius);
                Shape(control, "Mặt nút", face, outlined ? new Color32(251, 255, 241, 255) : Green,
                    radius, new Color32(199, 238, 109, 255), outlined ? 3 * box.height / 48 : 0);
                if (!outlined)
                    textColor = Color.white;
            }
            Label(control, "Nhãn", face, title, Mathf.RoundToInt(size), textColor, heading: true);
            return control;
        }

        private Button TextButton(ScreenId screen, string layer, string name, Action action)
        {
            Button button = TextButton(LayerAt(screen, layer), name, action);
            firstControl.TryAdd(screen, button);
            return button;
        }

        private Button TextButton(RectTransform visual, string name, Action action)
        {
            var target = Shape(visual, name, new Rect(0, 0, visual.sizeDelta.x, visual.sizeDelta.y), Color.clear);
            AppScreenLayout.Stretch(target.rectTransform);
            target.raycastTarget = true;
            var button = target.gameObject.AddComponent<FigmaTextButton>();
            button.targetGraphic = target;
            button.Initialize(visual);
            button.onClick.AddListener(() => action());
            return button;
        }

        private static void UseSpriteStates(Button button, Image image, Sprite pressed, Sprite disabled = null)
        {
            button.GetComponent<ControlFeedback>().enabled = false;
            button.targetGraphic = image;
            button.transition = Selectable.Transition.SpriteSwap;
            var states = new SpriteState { pressedSprite = pressed, disabledSprite = disabled };
            button.spriteState = states;
        }

        private InputField Field(ScreenId screen, string layer, string placeholder, int size,
            InputField.ContentType type, int maxLength)
        {
            var face = GetGraphic<UiShape>(screen, layer);
            var field = BindField(face, placeholder, size, type, maxLength);
            firstControl.TryAdd(screen, field);
            return field;
        }

        private InputField FieldOn(RectTransform parent, string name, Rect box, string placeholder, int size,
            InputField.ContentType type, int maxLength)
        {
            var face = Shape(parent, name, box, Color.white, 18, FieldGreen, 2);
            return BindField(face, placeholder, size, type, maxLength);
        }

        private InputField BindField(UiShape face, string placeholder, int size, InputField.ContentType type, int maxLength)
        {
            RectTransform inputRoot = face.rectTransform;
            face.raycastTarget = true;
            float trailing = type == InputField.ContentType.Password ? 68 : 18;
            var textBounds = new Rect(22, 0, inputRoot.sizeDelta.x - 22 - trailing, inputRoot.sizeDelta.y);
            Text empty = Label(inputRoot, "Gợi ý nhập", textBounds, placeholder, size, FieldGreen, TextAnchor.MiddleLeft);
            Text value = Label(inputRoot, "Giá trị", textBounds, "", size, FieldInk, TextAnchor.MiddleLeft);
            value.horizontalOverflow = HorizontalWrapMode.Overflow;
            value.verticalOverflow = VerticalWrapMode.Truncate;
            var field = inputRoot.gameObject.AddComponent<InputField>();
            field.targetGraphic = face;
            field.transition = Selectable.Transition.None;
            field.textComponent = value;
            field.placeholder = empty;
            field.contentType = type;
            if (type == InputField.ContentType.Custom)
                field.keyboardType = TouchScreenKeyboardType.PhonePad;
            field.characterLimit = maxLength;
            field.caretColor = DeepGreen;
            field.customCaretColor = true;
            field.caretWidth = 2;
            field.selectionColor = Pale;
            inputRoot.gameObject.AddComponent<InputFieldTapHelper>().Initialize(field);
            return field;
        }

        private void PasswordToggle(ScreenId page, InputField field, string iconLayer)
        {
            var icon = GetGraphic<Image>(page, iconLayer);
            Sprite closed = icon.sprite;
            resetPasswordFields += () =>
            {
                field.SetTextWithoutNotify("");
                field.inputType = InputField.InputType.Password;
                icon.sprite = closed;
                field.ForceLabelUpdate();
            };
            var toggle = ButtonOn((RectTransform)field.transform, "Hiện hoặc ẩn mật khẩu", new Rect(228, 4, 48, 48), () =>
            {
                bool show = field.inputType == InputField.InputType.Password;
                field.inputType = show ? InputField.InputType.Standard : InputField.InputType.Password;
                icon.sprite = show ? openEye : closed;
                field.ForceLabelUpdate();
                OnAuthPasswordToggled(page, field, show);
                if (field.interactable && field.gameObject.activeInHierarchy)
                {
                    if (EventSystem.current != null)
                        EventSystem.current.SetSelectedGameObject(field.gameObject);
                    field.ActivateInputField();
                    field.MoveTextEnd(false);
                }
            });
            RegisterPasswordToggleButton(field, toggle);
            icon.rectTransform.SetParent(toggle.transform, false);
            AppScreenLayout.Position(icon.rectTransform, (RectTransform)toggle.transform, new Rect(4, 4, 40, 40));
        }

        private void AddAgePicker(ScreenId screen)
        {
            foreach (string id in new[] { "age-current", "age-before", "age-after", "age-after-two", "age-after-three" })
                LayerAt(screen, id).gameObject.SetActive(false);

            RectTransform row = Place(Root(screen), "Cuộn tuổi", new Rect(0, 534, Width, 84));
            row.gameObject.AddComponent<RectMask2D>();
            ageWheel = row.gameObject.AddComponent<AgeWheel>();
            var numbers = new Text[15];
            for (int i = 0; i < numbers.Length; i++)
                numbers[i] = Label(row, "Tuổi " + (i + 3), new Rect(163, 0, 76, 84), (i + 3).ToString(),
                    28, Muted, heading: true);
            ageWheel.Initialize(numbers, value => selectedAge = value);

            AddAgeTarget("Giảm ba tuổi", 0, 45, -3);
            AddAgeTarget("Giảm hai tuổi", 45, 51, -2);
            AddAgeTarget("Giảm tuổi", 96, 67, -1);
            AddAgeTarget("Tuổi đã chọn", 163, 76, 0);
            AddAgeTarget("Tăng tuổi", 239, 55, 1);
            AddAgeTarget("Tăng hai tuổi", 294, 55, 2);
            AddAgeTarget("Tăng ba tuổi", 349, 53, 3);

            void AddAgeTarget(string name, int x, int width, int delta)
            {
                ButtonOn(row, name, new Rect(x, 0, width, 84), () => ageWheel.Step(delta), screen);
            }
        }

        private void RefreshAge() => ageWheel.ResetPosition(selectedAge);

        private static Rect AvatarCardBounds(int index) =>
            new Rect(index % 3 * (368f / 3), index / 3 * (368f / 3), 320f / 3, 320f / 3);

        private void BuildAvatarCards()
        {
            var root = Root(ScreenId.Avatar);
            avatarGrid = Place(root, "Chọn nhân vật", new Rect(22, 441, 352, 237.333f));
            avatarBorders = new UiShape[avatarPoses.Length];
            avatarShadows = new UiShape[avatarPoses.Length];
            for (int i = 0; i < avatarPoses.Length; i++)
            {
                Rect box = AvatarCardBounds(i);
                var tile = Place(avatarGrid, AvatarNames[i] + " · Thẻ", box);
                avatarShadows[i] = Shape(tile, "Bóng", new Rect(0, 8, box.width, box.height), Color.white, 20);
                avatarBorders[i] = Shape(tile, "Khung", new Rect(0, 0, box.width, box.height), Color.white,
                    20, Color.white, 5);
                var crop = Shape(tile, "Vùng ảnh", new Rect(5, 5, box.width - 10, box.height - 10), Color.white, 15);
                crop.gameObject.AddComponent<Mask>().showMaskGraphic = false;
                float width = i == 0 ? 118.3f : 115.6f;
                float top = i is 1 or 2 ? 0 : -3;
                var image = Place(crop.rectTransform, AvatarNames[i], new Rect((box.width - width) / 2 - 5,
                    top - 5, width, width * 185 / 161.79f)).gameObject.AddComponent<Image>();
                image.sprite = avatarPoses[i];
                image.raycastTarget = false;
                PaintAvatarCard(i, i == 0);
            }
        }

        private void PaintAvatarCard(int index, bool selected)
        {
            UiShape frame = avatarBorders[index];
            frame.border = selected ? Green : new Color32(255, 239, 198, 255);
            frame.SetVerticesDirty();
            avatarShadows[index].color = selected ? FieldGreen : new Color32(227, 207, 163, 255);
        }

        private void OpenAgeMenu()
        {
            var card = NoticeCard("Tuổi của bé", 408);
            for (int i = 0; i < 15; i++)
            {
                int age = i + 3;
                var box = new Rect(24 + i % 5 * 57, 82 + i / 5 * 56, 48, 43);
                ModalButton(card, age.ToString(), box, () =>
                {
                    selectedAge = age;
                    editAge.text = age.ToString();
                    CloseNotice();
                });
            }
            ModalButton(card, "Hủy", new Rect(79, 348, 170, 42), CloseNotice, outline: true);
        }

        private void AddMessageBelow(ScreenId screen, RectTransform control, bool leftAligned = false)
        {
            var message = Label(control, "Thông báo", default, "", 15, Warning,
                leftAligned ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, bold: true);
            var rect = message.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.right;
            rect.offsetMin = new Vector2(0, -30);
            rect.offsetMax = new Vector2(0, -6);
            messages[screen] = message;
        }

        private void AddMessageBetween(ScreenId screen, RectTransform above, RectTransform below)
        {
            var message = Label(Root(screen), "Thông báo", default, "", 15, Warning, bold: true);
            messages[screen] = message;
            FitMessageBetween(message.rectTransform, above, below);
        }

        // All three are siblings. Follow both edges as the safe area changes height.
        private static void FitMessageBetween(RectTransform row, RectTransform above, RectTransform below)
        {
            row.anchorMin = new Vector2(0, below.anchorMax.y);
            row.anchorMax = new Vector2(1, above.anchorMin.y);
            row.offsetMin = new Vector2(20, below.offsetMax.y);
            row.offsetMax = new Vector2(-20, above.offsetMin.y);
        }

        private void ShowMessage(ScreenId screen, string value)
        {
            if (messages.TryGetValue(screen, out Text message))
                message.text = value;
        }

        private RectTransform NoticeCard(string title, float height)
        {
            if (notice != null)
                CloseNotice(instant: true);
            var selected = EventSystem.current?.currentSelectedGameObject;
            returnFocus = selected == null ? null : selected.GetComponent<Selectable>();
            RectTransform root = Root(current);
            notice = Place(root, title, new Rect(0, 0, Width, Height));
            AppScreenLayout.Stretch(notice, -root.offsetMin, -root.offsetMax);
            var noticeGroup = notice.gameObject.AddComponent<CanvasGroup>();
            var overlay = Shape(notice, "Nền hộp thoại", new Rect(0, 0, Width, Height), new Color(0, 0, 0, 0.5f));
            AppScreenLayout.Stretch(overlay.rectTransform);
            overlay.raycastTarget = true;
            // Keep focus and keyboard navigation within the dialog.
            foreach (Selectable control in root.GetComponentsInChildren<Selectable>())
            {
                if (!control.interactable)
                    continue;
                noticeControls.Add(control);
                control.interactable = false;
            }
            var card = Shape(notice, "Hộp thoại", new Rect(37, (Height - height) / 2, 328, height), Cream,
                24, Gold, 3).rectTransform;
            card.anchorMin = card.anchorMax = Vector2.one * 0.5f;
            card.anchoredPosition = Vector2.zero;
            Label(card, "Tiêu đề", new Rect(16, 16, 296, 49), title, 26, Ink, heading: true);

            // Smooth backdrop fade + playful springy card pop-in
            StartMicroAnim(notice, "modal", 0.22f, t =>
            {
                float fadeT = Mathf.Clamp01(t / 0.72f);
                noticeGroup.alpha = 1f - (1f - fadeT) * (1f - fadeT);
                float rem = 1f - t;
                float ease = rem * rem * rem - 1.35f * t * rem * rem;
                float scale = 1f - 0.14f * ease;
                card.localScale = Vector3.one * scale;
            }, () =>
            {
                if (noticeGroup != null) noticeGroup.alpha = 1f;
                if (card != null) card.localScale = Vector3.one;
            });
            return card;
        }

        private void CloseNotice() => CloseNotice(instant: false);

        private void CloseNotice(bool instant)
        {
            if (notice == null)
                return;
            RectTransform closing = notice;
            notice = null;
            CancelMicroAnims(closing);
            foreach (Selectable control in noticeControls)
                if (control != null)
                    control.interactable = true;
            noticeControls.Clear();
            if (returnFocus != null && EventSystem.current != null)
                returnFocus.Select();
            returnFocus = null;

            if (instant || !closing.gameObject.activeInHierarchy)
            {
                closing.gameObject.SetActive(false);
                Destroy(closing.gameObject);
                return;
            }

            var group = closing.GetComponent<CanvasGroup>() ?? closing.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            var card = closing.Find("Hộp thoại") as RectTransform;
            float startAlpha = group.alpha;
            StartMicroAnim(closing, "modal-close", 0.13f, t =>
            {
                float ease = t * t;
                group.alpha = startAlpha * (1f - ease);
                if (card != null)
                    card.localScale = Vector3.one * Mathf.Lerp(1f, 0.92f, ease);
            }, () =>
            {
                if (closing != null)
                {
                    closing.gameObject.SetActive(false);
                    Destroy(closing.gameObject);
                }
            });
        }

        private void ModalButton(RectTransform card, string title, Rect box, Action action, bool outline = false)
        {
            var visual = BuildTextButton(card, "Nút " + title, box, outline ? "outline" : "primary", title,
                box.height * 24 / 56);
            Button button = TextButton(visual, title, action);
            if (Gamepad.current != null && EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null)
                button.Select();
        }

        private void SimpleNotice(string title, string description)
        {
            var card = NoticeCard(title, 242);
            var body = Label(card, "Nội dung", new Rect(24, 68, 280, 87), description, 17, Muted);
            body.lineSpacing = 1.15f;
            ModalButton(card, "OK", new Rect(91, 169, 146, 56), CloseNotice);
        }

        private void ShowNotice(int i)
        {
            if (i >= StickerNames.Length)
            {
                SimpleNotice("Sticker đang khóa", "Ô này chưa có nhiệm vụ.");
                return;
            }
            if (!HasSticker(i))
            {
                SimpleNotice("Sticker đang khóa", $"Hoàn thành nhiệm vụ chương {i + 1} để nhận sticker này nhé!");
                return;
            }

            var card = NoticeCard(StickerNames[i], 350);
            Image source = stickerCards[i];
            if (source != null)
                CopyImage(card, "Sticker", new Rect(85, 66, 158, 199), source);
            ModalButton(card, "OK", new Rect(91, 274, 146, 56), CloseNotice);
        }

        private void PlaceGuide(ScreenId screen, bool first)
        {
            Image example = GetGraphic<Image>(first ? ScreenId.OnboardingScan : ScreenId.OnboardingStory,
                first ? "3655:11983" : "3686:12380");
            if (example != null)
                CopyImage(Root(screen), "Minh họa hướng dẫn", new Rect(80, 147, 242, 302), example);
            Label(Root(screen), "Bước hướng dẫn", new Rect(27, 470, 348, 46),
                first ? "Tìm biểu tượng AR" : "Giữ máy thật chắc tay", 27, Ink, heading: true);
            var guideBody = Label(Root(screen), "Nội dung hướng dẫn", new Rect(44, 522, 314, 84),
                first ? "Mở sách đến trang có biểu tượng AR và đặt sách ở nơi đủ sáng."
                    : "Mở Quét AR và đưa trọn trang sách vào khung. Chờ nhân vật xuất hiện nhé!",
                17, Muted);
            guideBody.lineSpacing = 1.15f;
        }

        private static Image CopyImage(RectTransform parent, string name, Rect box, Image source)
        {
            Image image = Place(parent, name, box).gameObject.AddComponent<Image>();
            image.sprite = source.sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        private void BindWardrobe()
        {
            var screen = ScreenId.Wardrobe;
            AddFooterBleed(screen, new Color32(255, 250, 237, 255));
            AddBack(screen);
            wardrobeCancel = LayerAt(screen, "3585:7323");
            wardrobeSave = LayerAt(screen, "3585:7324");
            wardrobeButtonY = wardrobeSave.anchoredPosition.y;
            TextButton(screen, "3585:7323", "Hủy", Back);
            TextButton(screen, "3585:7324", "Lưu", SaveOutfit);
            wardrobeBalance = GetGraphic<Text>(screen, "wardrobe-coin-count");
            var stage = LayerAt(screen, "3585:7199");
            wardrobeCharacter = stage.Find("Nhân vật").GetComponent<Image>();

            outfitTabHighlight = LayerAt(screen, "wardrobe-tab-highlight");
            outfitTabIcons = new Image[4];
            string[] categories = { "Áo", "Quần", "Giày", "Mũ" };
            for (int i = 0; i < categories.Length; i++)
            {
                int category = i;
                outfitTabIcons[i] = GetGraphic<Image>(screen, $"wardrobe-tab-{i}");
                var box = new Rect(17 + i * 92, 413, 92, 48);
                Button tab = Hit(screen, categories[i], box, () => { outfitCategory = category; RefreshWardrobe(animate: true); });
                tab.GetComponent<ControlFeedback>().enabled = false;
            }
            wardrobeClothes = new[]
            {
                LayerAt(screen, "3624:6041"), LayerAt(screen, "wardrobe-price-2"),
                LayerAt(screen, "wardrobe-price-3"), LayerAt(screen, "wardrobe-price-4")
            };
            outfitControls = new Button[5];
            outfitFrames = new UiShape[5];
            // Single reusable "None" (⊘) tile for categories without outfits yet (Quần, Giày, Mũ).
            var emptyBox = new Rect(17, 479, 113, 112);
            wardrobeEmptyTile = Place(Root(screen), "Ô trống mặc định", emptyBox);
            Shape(wardrobeEmptyTile, "Bóng", new Rect(0, 5, 113, 112), SettingsShadow, 22);
            Shape(wardrobeEmptyTile, "Thẻ", new Rect(0, 0, 113, 112), Color.white, 22, CardBorder, 3);
            var noneIcon = Place(wardrobeEmptyTile, "Biểu tượng không mặc", new Rect(24, 24, 65, 64)).gameObject.AddComponent<Image>();
            noneIcon.sprite = GetGraphic<Image>(screen, "outfit-0")?.sprite;
            noneIcon.preserveAspect = true;
            noneIcon.raycastTarget = false;
            wardrobeEmptyTile.gameObject.SetActive(false);

            for (int i = 0; i < outfitControls.Length; i++)
            {
                int outfit = i;
                var box = new Rect(17 + i % 3 * 128, 479 + i / 3 * 126.5f, 113, 112);
                outfitFrames[i] = Shape(Root(screen), "Trang phục đang chọn", box, Color.clear, 22, Green, 4);
                outfitControls[i] = Hit(screen, i == 0 ? "Không mặc áo" : $"Áo {i}", box,
                    () =>
                    {
                        if (outfitCategory != 0)
                        {
                            PlayPop(wardrobeEmptyTile, 0.95f, 1.03f, 0.18f);
                            return;
                        }
                        bool changed = chosenOutfit != outfit;
                        chosenOutfit = outfit;
                        RefreshWardrobe(animate: true);
                        if (changed && wardrobeCharacter != null)
                            PlayPop(wardrobeCharacter.rectTransform, 0.93f, 1.045f, 0.22f);
                    });
                outfitSprites[i] = GetGraphic<Image>(screen, $"outfit-{i}")?.sprite;
                if (i >= 2)
                    GetGraphic<Text>(screen, $"wardrobe-price-{i}").text = defaults.Price(i).ToString();
                else if (i == 1 && defaults.bluePrice > 0)
                {
                    var tile = (RectTransform)outfitControls[i].transform;
                    CopyImage(tile, "Xu", new Rect(30, 78, 21, 22), GetGraphic<Image>(screen, "wardrobe-gem"));
                    Label(tile, "Giá áo xanh", new Rect(53, 77, 55, 24), defaults.bluePrice.ToString(),
                        18, new Color32(102, 102, 102, 255), TextAnchor.MiddleLeft);
                }
            }
            outfitPreview = CreateShirtLayer(wardrobeCharacter);
            AddMessageBetween(screen, wardrobeClothes[0], wardrobeSave);
        }

        private RectTransform wardrobeCancel, wardrobeSave;
        private float wardrobeButtonY;

        private void LayoutWardrobeMessage()
        {
            // Include the grid's painted shadow and the outline of the last selectable tile.
            RectTransform grid = wardrobeClothes[0];
            RectTransform frame = outfitFrames[4].rectTransform;
            float Bottom(RectTransform item) => item.localPosition.y + item.rect.yMin;
            RectTransform above = Bottom(grid) < Bottom(frame) ? grid : frame;
            var position = wardrobeSave.anchoredPosition;
            float originalTop = wardrobeSave.localPosition.y + wardrobeSave.rect.yMax + wardrobeButtonY - position.y;
            const float minimumGap = 44;
            position.y = wardrobeButtonY - Mathf.Max(0, minimumGap - (Bottom(above) - originalTop));
            wardrobeSave.anchoredPosition = position;
            wardrobeCancel.anchoredPosition = new Vector2(wardrobeCancel.anchoredPosition.x, position.y);
            FitMessageBetween(messages[ScreenId.Wardrobe].rectTransform, above, wardrobeSave);
        }

        private static Image CreateShirtLayer(Image portrait)
        {
            var shirt = Place(portrait.rectTransform, "Áo nhân vật", default).gameObject.AddComponent<Image>();
            shirt.raycastTarget = false;
            shirt.enabled = false;
            return shirt;
        }

        // Shoulder center and neckline in the 244 x 279 Figma pose, in AvatarNames order.
        private static readonly Vector2[] ShirtShoulders =
        {
            new(123.2f, 192), new(119.5f, 192), new(119.5f, 192),
            new(121.5f, 193), new(119.5f, 192), new(119.5f, 194)
        };

        private void DressPortrait(Image shirt, int avatar, int outfit)
        {
            shirt.sprite = outfitSprites[outfit];
            shirt.enabled = outfit > 0 && shirt.sprite != null;
            if (!shirt.enabled)
                return;
            // Each 192 x 192 icon has visible cloth at x [1,191), y [42,118).
            // Fit that area across the shoulders down to the hips, leaving the hands and feet visible.
            Vector2 shoulder = ShirtShoulders[avatar];
            const float clothWidth = 80;
            float clothHeight = 237 - shoulder.y;
            float width = clothWidth * 192 / 190;
            float height = clothHeight * 192 / 76;
            float top = shoulder.y - clothHeight * 42 / 76;
            var rect = shirt.rectTransform;
            var parent = (RectTransform)rect.parent;
            Vector2 size = parent.rect.size;
            float scale = Mathf.Min(size.x / 244, size.y / 279);
            Vector2 pose = new Vector2(244 * scale / size.x, 279 * scale / size.y);
            Vector2 inset = Vector2.Scale(Vector2.one - pose, parent.pivot);
            rect.anchorMin = inset + Vector2.Scale(pose, new Vector2((shoulder.x - width / 2) / 244, 1 - (top + height) / 279));
            rect.anchorMax = inset + Vector2.Scale(pose, new Vector2((shoulder.x + width / 2) / 244, 1 - top / 279));
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private void OpenWardrobe()
        {
            chosenOutfit = wornOutfit;
            outfitCategory = 0;
            Open(ScreenId.Wardrobe);
        }

        private void RefreshWardrobe(bool animate = false)
        {
            wardrobeBalance.text = coins.ToString();
            wardrobeCharacter.sprite = avatarPoses[storedAvatar];
            DressPortrait(outfitPreview, storedAvatar, chosenOutfit);
            Vector2 tabTarget = new Vector2(63.5f + 92 * outfitCategory, outfitTabHighlight.anchoredPosition.y);
            if (animate)
                AnimateAnchoredPosition(outfitTabHighlight, tabTarget, 0.18f, "wardrobe-tab");
            else
                outfitTabHighlight.anchoredPosition = tabTarget;
            for (int i = 0; i < outfitTabIcons.Length; i++)
                outfitTabIcons[i].color = i == outfitCategory ? new Color32(251, 255, 241, 255) : FieldGreen;
            bool showClothes = outfitCategory == 0;
            foreach (RectTransform layer in wardrobeClothes)
                layer.gameObject.SetActive(showClothes);
            if (wardrobeEmptyTile != null)
                wardrobeEmptyTile.gameObject.SetActive(!showClothes);
            for (int i = 0; i < outfitControls.Length; i++)
            {
                outfitControls[i].gameObject.SetActive(showClothes || i == 0);
                outfitFrames[i].gameObject.SetActive(showClothes ? i == chosenOutfit : i == 0);
            }
            ShowMessage(ScreenId.Wardrobe, showClothes ? "" : "Danh mục này chưa có trang phục.");
        }

        private void SaveOutfit()
        {
            if (outfitCategory != 0)
            {
                Back();
                return;
            }
            int cost = defaults.Price(chosenOutfit);
            if ((ownedOutfits & (1 << chosenOutfit)) == 0)
            {
                if (coins < cost)
                {
                    ArAudioManager.Instance?.PlayErrorShake();
                    ShowMessage(ScreenId.Wardrobe, "Bé chưa có đủ xu để mua áo này.");
                    return;
                }
                coins -= cost;
                ownedOutfits |= 1 << chosenOutfit;
            }
            wornOutfit = chosenOutfit;
            SaveAccount();
            ArAudioManager.Instance?.PlayWardrobeEquip();
            Back();
        }

        private void BindInbox()
        {
            var screen = ScreenId.Inbox;
            var root = Root(screen);
            allPill = GetGraphic<UiShape>(screen, "3635:8211");
            unreadPill = GetGraphic<UiShape>(screen, "3635:8213");
            allLabel = GetGraphic<Text>(screen, "3635:8212");
            unreadLabel = GetGraphic<Text>(screen, "3635:8214");
            AddBack(screen);
            Hit(screen, "Tất cả", 16, 129, 87, 48, () => { unreadOnly = false; RefreshInbox(animate: true); });
            Hit(screen, "Chưa đọc", 115, 129, 108, 48, () => { unreadOnly = true; RefreshInbox(animate: true); });
            string[] titleIds = { "3635:8220", "3635:8227", "3635:8234", "3635:8240" };
            string[] messageIds = { "3635:8221", "3635:8228", "3635:8235", "3635:8241" };
            string[] faceIds = { "3635:8215", "3635:8224", "3635:8231", "3635:8237" };
            string[] iconIds = { "3635:8216", "3635:8225", "3635:8231-icon", "3635:8237-icon" };
            string[] timeIds = { "3635:8222", "3635:8229", "3635:8236", "3635:8242" };

            for (int i = 0; i < faceIds.Length; i++)
            {
                int slot = i;
                Text title = GetGraphic<Text>(screen, titleIds[i]);
                Text message = GetGraphic<Text>(screen, messageIds[i]);
                int top = 189 + 114 * i;
                RectTransform row = Place(root, $"Thư {i + 1}", new Rect(0, top, Width, 105));
                var face = GetGraphic<UiShape>(screen, faceIds[i]);
                var shadow = GetGraphic<UiShape>(screen, faceIds[i] + "-shadow");
                if (shadow == null)
                    shadow = Shape(row, "Bóng thẻ thư", new Rect(16, 5, 370, 100), SettingsShadow, 24);
                else
                    MoveToRow(shadow.rectTransform);
                foreach (RectTransform item in new[] { face.rectTransform, LayerAt(screen, iconIds[i]),
                    title.rectTransform, message.rectTransform, LayerAt(screen, timeIds[i]) })
                {
                    MoveToRow(item);
                }
                var dot = GetGraphic<UiShape>(screen, faceIds[i] + "-dot");
                if (dot == null)
                    dot = Shape(row, "Chấm chưa đọc", new Rect(83.5f, 9.5f, 19, 19),
                        new Color32(237, 93, 93, 255), 9.5f, Color.white, 2.5f);
                else
                    MoveToRow(dot.rectTransform);
                mailRows.Add(new MailRow { root = row, face = face, shadow = shadow, dot = dot, title = title });
                ButtonOn(row, title.text, new Rect(16, 0, 370, 100), () =>
                {
                    inboxRead |= 1 << slot;
                    SaveAccount();
                    RefreshInbox();
                    SimpleNotice(title.text, message.text);
                });

                void MoveToRow(RectTransform item)
                {
                    item.SetParent(row, false);
                    item.anchoredPosition += new Vector2(0, top);
                }
            }
        }

        private void RefreshInbox(bool animate = false)
        {
            int unread = 0, visible = 0;
            for (int i = 0; i < mailRows.Count; i++)
            {
                MailRow row = mailRows[i];
                bool read = (inboxRead & (1 << i)) != 0;
                bool show = !unreadOnly || !read;
                if (!read)
                    unread++;
                row.root.gameObject.SetActive(show);
                if (show)
                {
                    Vector2 targetPos = new Vector2(Width / 2f, -(189 + 114 * visible++ + 52.5f));
                    if (animate)
                        AnimateAnchoredPosition(row.root, targetPos, 0.20f, "inbox-row");
                    else
                        row.root.anchoredPosition = targetPos;
                }
                row.shadow.enabled = row.dot.enabled = !read;
                row.face.color = read ? Cream : Color.white;
                row.title.color = read ? Muted : Ink;
            }
            PaintInboxFilter(allPill, allLabel, !unreadOnly);
            PaintInboxFilter(unreadPill, unreadLabel, unreadOnly);
            unreadLabel.text = $"Chưa đọc ({unread})";
        }

        private void PaintInboxFilter(UiShape pill, Text label, bool active)
        {
            pill.color = active ? Green : Color.white;
            pill.border = CardBorder;
            pill.borderWidth = active ? 0 : 2;
            pill.SetVerticesDirty();
            label.color = active ? Color.white : Muted;
            label.font = active ? heavyTitleFont : titleFont;
        }

        private void BindSettings()
        {
            var screen = ScreenId.Settings;
            AddBack(screen);
            settingsPhone = GetGraphic<Text>(screen, "settings-phone");
            var audio = ArAudioManager.Ensure(defaults);
            BindSlider("Nhạc nền", defaults.music, value => audio.SetMusicVolume(value));
            BindSlider("Âm thanh AR", defaults.arVolume, value => audio.SetArVolume(value));
            BindSlider("Hiệu ứng âm thanh", defaults.effects, value => audio.SetEffectsVolume(value));
            BindSlider("Cỡ chữ", defaults.textSize, ApplyTextSize);
            BindToggle("Rung", defaults.vibration);
            BindToggle("Phản hồi chạm", defaults.touchFeedback, on => audio.SetTouchFeedback(on));
            TextButton(screen, "3635:8191", "Đổi số điện thoại", ChangePhone);
            TextButton(screen, "3635:8199", "Đổi mật khẩu", ChangePassword);
            Hit(screen, "Đăng xuất", 132, 750, 138, 48, () =>
            {
                var card = NoticeCard("Đăng xuất?", 179);
                ModalButton(card, "Hủy", new Rect(24, 86, 127, 48), CloseNotice, outline: true);
                ModalButton(card, "Đăng xuất", new Rect(176, 86, 128, 48), SignOut);
            }, true);
        }

        private void BuildSettingsControls()
        {
            BuildSlider("Nhạc nền", 210, 194, defaults.music);
            BuildSlider("Âm thanh AR", 210, 236, defaults.arVolume);
            BuildSlider("Hiệu ứng âm thanh", 210, 278, defaults.effects);
            BuildSlider("Cỡ chữ", 208, 397, defaults.textSize);
            BuildToggle("Rung", 432, defaults.vibration);
            BuildToggle("Phản hồi chạm", 468, defaults.touchFeedback);
        }

        private void BuildSlider(string name, int x, int y, float initial)
        {
            var view = ViewFor(ScreenId.Settings);
            var root = Place(view.content, name, new Rect(x - 10, y - ContentTop(view), 176, 24));
            var target = Shape(root, "Vùng kéo", new Rect(0, 0, 176, 24), Color.clear);
            target.raycastTarget = true;
            Shape(root, "Thanh trượt", new Rect(10, 8, 156, 8), new Color32(239, 226, 196, 255), 4);
            UiShape fill = Shape(root, "Giá trị", new Rect(10, 8, 156, 8), Green, 4);
            var handleArea = Place(root, "Hành trình nút kéo", new Rect(10, 0, 156, 24));
            RectTransform handle = Place(handleArea, "Nút kéo", new Rect(0, 0, 24, 24));
            handle.anchoredPosition = new Vector2(0, -12);
            Shape(handle, "Bóng nút", new Rect(0, 2, 24, 24), SettingsShadow, 12);
            UiShape face = Shape(handle, "Mặt nút", new Rect(0, 0, 24, 24), Color.white, 12, Green, 3.5f);
            Slider slider = root.gameObject.AddComponent<Slider>();
            slider.handleRect = handle;
            slider.targetGraphic = face;
            slider.transition = Selectable.Transition.None;
            slider.SetValueWithoutNotify(initial);
            PaintSlider(fill.rectTransform, initial);
        }

        private void BindSlider(string name, float initial, Action<float> changed = null)
        {
            Transform root = ViewFor(ScreenId.Settings).content.Find(name);
            var slider = root.GetComponent<Slider>();
            var fill = (RectTransform)root.Find("Giá trị");
            string key = Prefs + "Settings." + name;
            slider.SetValueWithoutNotify(PlayerPrefs.GetFloat(key, initial));
            PaintSlider(fill, slider.value);
            changed?.Invoke(slider.value);
            slider.onValueChanged.AddListener(value =>
            {
                PaintSlider(fill, value);
                changed?.Invoke(value);
                PlayerPrefs.SetFloat(key, value);
            });
        }

        private static void PaintSlider(RectTransform fill, float value)
        {
            float width = 156 * value;
            fill.sizeDelta = new Vector2(width, 8);
            fill.anchoredPosition = new Vector2(10 + width / 2, -12);
        }

        private void BuildToggle(string name, int y, bool initial)
        {
            var view = ViewFor(ScreenId.Settings);
            var root = Place(view.content, name, new Rect(314, y - ContentTop(view), 52, 30));
            UiShape track = Shape(root, "Công tắc", new Rect(0, 0, 52, 30), Green, 15);
            track.raycastTarget = true;
            var knob = Place(root, "Nút trắng", new Rect(25, 3, 24, 24));
            Shape(knob, "Bóng", new Rect(0, 1, 24, 24), new Color(0, 0, 0, 0.12f), 12);
            Shape(knob, "Mặt nút", new Rect(0, 0, 24, 24), Color.white, 12);
            Toggle toggle = root.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = track;
            toggle.transition = Selectable.Transition.None;
            toggle.SetIsOnWithoutNotify(initial);
            track.color = initial ? Green : Pale;
            knob.anchoredPosition = new Vector2(initial ? 37 : 15, -15);
        }

        private void BindToggle(string name, bool initial, Action<bool> changed = null)
        {
            Transform root = ViewFor(ScreenId.Settings).content.Find(name);
            var toggle = root.GetComponent<Toggle>();
            var track = root.Find("Công tắc").GetComponent<UiShape>();
            var knob = (RectTransform)root.Find("Nút trắng");
            string key = Prefs + "Settings." + name;
            toggle.SetIsOnWithoutNotify(PlayerPrefs.GetInt(key, initial ? 1 : 0) == 1);
            changed?.Invoke(toggle.isOn);
            Refresh(toggle.isOn, instant: true);
            toggle.onValueChanged.AddListener(on =>
            {
                Refresh(on, instant: false);
                PlayerPrefs.SetInt(key, on ? 1 : 0);
                changed?.Invoke(on);
                ArAudioManager.Instance?.PlayButtonTap();
                if (on && Application.isMobilePlatform)
                    Handheld.Vibrate();
                PlayerPrefs.Save();
            });
            return;

            void Refresh(bool on, bool instant)
            {
                Color targetColor = on ? Green : Pale;
                Vector2 targetPos = new Vector2(on ? 37 : 15, -15);
                if (instant)
                {
                    track.color = targetColor;
                    knob.anchoredPosition = targetPos;
                }
                else
                {
                    AnimateGraphicColor(track, targetColor, 0.16f);
                    AnimateAnchoredPosition(knob, targetPos, 0.16f, "toggle-knob");
                }
            }
        }

        private readonly List<(Text label, int baseSize)> scalableTexts = new();

        private void CollectScalableTexts()
        {
            if (scalableTexts.Count > 0)
                return;

            void AddText(Text t)
            {
                if (t != null)
                    scalableTexts.Add((t, t.fontSize));
            }

            AddText(homeName);
            AddText(profileName);
            AddText(GetGraphic<Text>(ScreenId.Guide, "3418:9194"));
            AddText(GetGraphic<Text>(ScreenId.GuideNext, "3418:9593"));
            AddText(Root(ScreenId.Guide).Find("Nội dung hướng dẫn")?.GetComponent<Text>());
            AddText(Root(ScreenId.GuideNext).Find("Nội dung hướng dẫn")?.GetComponent<Text>());
            AddText(GetGraphic<Text>(ScreenId.OnboardingScan, "3635:8388"));
            AddText(GetGraphic<Text>(ScreenId.OnboardingStory, "3635:8414"));
            AddText(GetGraphic<Text>(ScreenId.OnboardingStickers, "3635:8446"));
            AddText(GetGraphic<Text>(ScreenId.Welcome, "3298:9739"));
            AddText(GetGraphic<Text>(ScreenId.Home, "scan-card-hint"));
            AddText(GetGraphic<Text>(ScreenId.Home, "home-guide-hint"));
            AddText(GetGraphic<Text>(ScreenId.Home, "discover-intro"));
            AddText(GetGraphic<Text>(ScreenId.Books, "3410:8327"));
            AddText(GetGraphic<Text>(ScreenId.Quiz, "quiz-question"));
            foreach (string id in new[] { "3635:8221", "3635:8228", "3635:8235", "3635:8241" })
                AddText(GetGraphic<Text>(ScreenId.Inbox, id));
            foreach (string id in new[] { "3624:7995", "3624:7999", "3624:8003", "3624:8009", "3624:8013", "3624:8016" })
                AddText(GetGraphic<Text>(ScreenId.Settings, id));
        }

        private void ApplyTextSize(float value)
        {
            CollectScalableTexts();
            float neutral = Mathf.Clamp(defaults.textSize, 0.1f, 0.9f);
            float scale = value <= neutral
                ? Mathf.Lerp(0.90f, 1.0f, value / neutral)
                : Mathf.Lerp(1.0f, 1.12f, (value - neutral) / (1f - neutral));
            for (int i = 0; i < scalableTexts.Count; i++)
            {
                var entry = scalableTexts[i];
                if (entry.label != null)
                    entry.label.fontSize = Mathf.Max(11, Mathf.RoundToInt(entry.baseSize * scale));
            }
        }

        private void ChangePhone()
        {
            var card = NoticeCard("Số điện thoại", 265);
            var field = FieldOn(card, "Số điện thoại", new Rect(31, 80, 266, 50), "Nhập số điện thoại", 16,
                InputField.ContentType.Custom, 15);
            field.SetTextWithoutNotify(phoneNumber);
            Text feedback = Label(card, "Lỗi", new Rect(31, 130, 266, 52), "", 14, Warning);
            ModalButton(card, "Hủy", new Rect(31, 182, 120, 46), CloseNotice, outline: true);
            ModalButton(card, "Lưu", new Rect(177, 182, 120, 46), () =>
            {
                string newPhone = NormalizePhone(field.text);
                if (newPhone == null)
                {
                    feedback.text = "Số điện thoại cần từ 9 đến 12 chữ số.";
                    return;
                }
                if (activeAccount == null || (newPhone != phoneNumber && accounts.Find(newPhone) != null))
                {
                    feedback.text = activeAccount == null ? "Hãy đăng nhập trước." : "Số điện thoại này đã đăng ký.";
                    return;
                }
                phoneNumber = activeAccount.phone = accounts.session = newPhone;
                settingsPhone.text = phoneNumber;
                SaveAccount();
                CloseNotice();
            });
        }

        private void BindScan()
        {
            const ScreenId screen = ScreenId.Scan;
            var root = Root(screen);
            // Older generated scenes include a mock camera, scan brackets and status illustrations.
            foreach (var layer in new[] { "3342:11294", "3342:11295", "3342:11306", "3342:11308", "scan-state-shadow",
                         "scan-state-card", "3345:11578", "scan-status-title", "scan-status-hint" })
                LayerAt(screen, layer)?.gameObject.SetActive(false);
            root.Find("Background").gameObject.SetActive(false);
            scanOverlay = Place(root, "Giao diện tìm ảnh", default);
            AppScreenLayout.Stretch(scanOverlay);
            scanOverlay.SetAsFirstSibling();
            scanTop = LayerAt(screen, "3342:11296");
            scanBottom = LayerAt(screen, "3342:11297");
            var frame = LayerAt(screen, "3342:11300");
            ScanCornerShade.FitBehind(frame, scanTop.GetComponent<Graphic>().color);
            scanBeam = LayerAt(screen, "3342:11302");
            foreach (var part in new[] { scanTop, scanBottom, LayerAt(screen, "3342:11298"),
                         LayerAt(screen, "3342:11299"), (RectTransform)frame.parent, scanBeam })
                part.SetParent(scanOverlay, false);
            scanTop.anchorMin = new Vector2(0, .5f);
            scanTop.anchorMax = Vector2.one;
            scanTop.offsetMin = new Vector2(0, Height * .5f - 236);
            scanBottom.anchorMin = Vector2.zero;
            scanBottom.anchorMax = new Vector2(1, .5f);
            scanBottom.offsetMax = new Vector2(0, Height * .5f - 616);
            if (!UseDeviceAR)
            {
                var bracket = frame.GetComponent<Graphic>();
                bracket.raycastTarget = true;
                var previewButton = frame.gameObject.AddComponent<Button>();
                previewButton.transition = Selectable.Transition.None;
                previewButton.targetGraphic = bracket;
                previewButton.onClick.AddListener(() => bookScanner?.RecognizePreview());
            }
            AddBack(screen);
            // Unified warm-cream 3D-bevel storybook pill matched 1:1 with the C1 & C2 in-game top HUD!
            scanGuide = new GameObject("Hướng dẫn nhận diện", typeof(RectTransform)).GetComponent<RectTransform>();
            scanGuide.SetParent(root, false);
            scanGuide.anchorMin = new Vector2(0f, 1f);
            scanGuide.anchorMax = new Vector2(1f, 1f);
            scanGuide.pivot = new Vector2(0.5f, 1f);
            scanGuide.offsetMin = new Vector2(68f, -108f);
            scanGuide.offsetMax = new Vector2(-12f, -58f);

            var guideAmb = new GameObject("Bóng mềm", typeof(RectTransform)).AddComponent<UiShape>();
            guideAmb.transform.SetParent(scanGuide, false);
            AppScreenLayout.Stretch(guideAmb.rectTransform, new Vector2(2f, -7f), new Vector2(-2f, -2f));
            guideAmb.color = ThinkingAmbientShadow;
            guideAmb.radius = 22f;
            guideAmb.raycastTarget = false;

            var guideBevel = new GameObject("Bóng nổi 3D", typeof(RectTransform)).AddComponent<UiShape>();
            guideBevel.transform.SetParent(scanGuide, false);
            AppScreenLayout.Stretch(guideBevel.rectTransform, new Vector2(0f, -4f), new Vector2(0f, -4f));
            guideBevel.color = SettingsShadow;
            guideBevel.radius = 22f;
            guideBevel.raycastTarget = false;

            var guideFace = new GameObject("Nền hướng dẫn", typeof(RectTransform)).AddComponent<UiShape>();
            guideFace.transform.SetParent(scanGuide, false);
            AppScreenLayout.Stretch(guideFace.rectTransform);
            guideFace.color = Cream;
            guideFace.border = CardBorder;
            guideFace.borderWidth = 1.5f;
            guideFace.radius = 22f;
            guideFace.raycastTarget = false;

            var statusText = new GameObject("Trạng thái AR", typeof(RectTransform)).AddComponent<Text>();
            statusText.transform.SetParent(scanGuide, false);
            AppScreenLayout.Stretch(statusText.rectTransform, new Vector2(15f, 0f), new Vector2(-15f, 0f));
            statusText.font = boldFont ? boldFont : bodyFont;
            statusText.fontSize = 15;
            statusText.resizeTextForBestFit = true;
            statusText.resizeTextMinSize = 12;
            statusText.resizeTextMaxSize = 15;
            statusText.fontStyle = FontStyle.Bold;
            statusText.alignment = TextAnchor.MiddleCenter;
            statusText.color = Ink;
            statusText.raycastTarget = false;
            messages[screen] = statusText;
            TextButton(ScreenId.StickerPrize, "sticker-ok", "OK", () => Open(ScreenId.Stickers, true));
            AddBack(ScreenId.StickerPrize);
        }

#if UNITY_IOS
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern int ARApp_CameraAuthorizationStatus();

        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern void ARApp_RequestCameraAccess();
#endif

        private IEnumerator StartCamera()
        {
#if UNITY_ANDROID
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
            {
                bool resolved = false;
                var callbacks = new UnityEngine.Android.PermissionCallbacks();
                callbacks.PermissionGranted += _ => resolved = true;
                callbacks.PermissionDenied += _ => resolved = true;
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Camera, callbacks);
                float deadline = Time.realtimeSinceStartup + 25;
                while (!resolved && current == ScreenId.Scan && Time.realtimeSinceStartup < deadline)
                    yield return null;
            }
            bool authorized = UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera);
#elif UNITY_IOS
            // Use the native AVFoundation request: Application.RequestUserAuthorization never showed
            // the system prompt on device, so the app never appeared under Settings > Camera.
            if (ARApp_CameraAuthorizationStatus() == 0)
            {
                ARApp_RequestCameraAccess();
                float deadline = Time.realtimeSinceStartup + 60;
                while (ARApp_CameraAuthorizationStatus() == 0 && current == ScreenId.Scan &&
                       Time.realtimeSinceStartup < deadline)
                    yield return null;
            }
            bool authorized = ARApp_CameraAuthorizationStatus() == 3;
#else
            if (!Application.HasUserAuthorization(UserAuthorization.WebCam))
                yield return Application.RequestUserAuthorization(UserAuthorization.WebCam);
            bool authorized = Application.HasUserAuthorization(UserAuthorization.WebCam);
#endif
            if (current != ScreenId.Scan) yield break;
            if (!authorized)
            {
                ShowMessage(ScreenId.Scan, "Hãy cho phép ứng dụng sử dụng camera.");
                yield break;
            }
            yield return StartCoroutine(UnityEngine.XR.ARFoundation.ARSession.CheckAvailability());
            if (UnityEngine.XR.ARFoundation.ARSession.state == UnityEngine.XR.ARFoundation.ARSessionState.NeedsInstall)
                yield return StartCoroutine(UnityEngine.XR.ARFoundation.ARSession.Install());
            var state = UnityEngine.XR.ARFoundation.ARSession.state;
            if (state != UnityEngine.XR.ARFoundation.ARSessionState.Ready &&
                state != UnityEngine.XR.ARFoundation.ARSessionState.SessionTracking &&
                state != UnityEngine.XR.ARFoundation.ARSessionState.SessionInitializing)
            {
                ShowMessage(ScreenId.Scan, "Thiết bị chưa sẵn sàng cho AR.");
                yield break;
            }
            OpenBookScanner(false);
        }

        private void OpenBookScanner(bool preview)
        {
            if (bookScanner || current != ScreenId.Scan) return;
            if (!defaults.bookScanner)
            {
                ShowMessage(ScreenId.Scan, "Chưa có mẫu AR cho trang này.");
                return;
            }
            previousCamera = Camera.main;
            if (previousCamera) previousCamera.enabled = false;
            bookScanner = Instantiate(defaults.bookScanner);
            bookScanner.VisibilityChanged += OnPageVisibilityChanged;
            bookScanner.MissionCompleted += OnChapterMissionCompleted;
            bookScanner.Begin(preview, defaults);
            if (preview && !bookScanner.HasPreview)
                ShowMessage(ScreenId.Scan, "Chương này chưa có trang AR.");
        }

        private IGuidedBookPage guidedPage;
        private IAssemblyGuidedPage assemblyPage;
        private IThinkingMeterPage thinkingPage;

        private void ShowChapterHint(string hint)
        {
            if (thinkingPage != null) return;
            if (assemblyPage != null)
            {
                SetChapterOneHint(hint);
                return;
            }
            ShowMessage(ScreenId.Scan, hint);
        }

        private void OnPageVisibilityChanged(BookPageContent page)
        {
            bool wasVisible = scanOverlay != null && !scanOverlay.gameObject.activeSelf;
            if (guidedPage != null)
            {
                guidedPage.HintChanged -= ShowChapterHint;
                guidedPage.RewardReadyChanged -= OnGuidedRewardReady;
                if (page == null) guidedPage.OnTrackingLost();
            }
            if (thinkingPage != null)
            {
                thinkingPage.ThinkingChanged -= OnThinkingChanged;
                thinkingPage.DragGuideChanged -= SetChapterTwoDragGuide;
            }
            guidedPage = page as IGuidedBookPage;
            assemblyPage = page as IAssemblyGuidedPage;
            thinkingPage = page as IThinkingMeterPage;
            bool visible = page != null;
            scanOverlay.gameObject.SetActive(!visible);
            scanGuide.gameObject.SetActive(!visible);
            var audio = ArAudioManager.Instance;
            if (!visible)
            {
                audio?.StopArLoops();
                audio?.StopVoice();
                if (current == ScreenId.Scan)
                    audio?.PlayBgm(ArAudioManager.BgmTrack.ScanAmbient, 0.5f);
                ShowRewardBanner(false);
                ShowChapterOneHud(false);
                ShowChapterTwoHud(false);
                ShowMessage(ScreenId.Scan, "Hướng camera vào trang sách có hình AR");
            }
            else if (!wasVisible)
            {
                audio?.PlayScanFound();
            }
            if (guidedPage != null)
            {
                guidedPage.HintChanged += ShowChapterHint;
                guidedPage.RewardReadyChanged += OnGuidedRewardReady;
                if (thinkingPage == null && assemblyPage == null)
                {
                    scanGuide.gameObject.SetActive(true);
                    ShowChapterHint(guidedPage.Hint);
                    ShowRewardBanner(guidedPage.IsRewardReady, guidedPage.RewardCaption);
                }
                else
                {
                    scanGuide.gameObject.SetActive(false);
                    if (assemblyPage != null)
                        ShowRewardBanner(guidedPage.IsRewardReady, guidedPage.RewardCaption);
                    else
                        ShowRewardBanner(false);
                }
            }
            if (assemblyPage != null)
            {
                audio?.PlayBgm(ArAudioManager.BgmTrack.C1Workshop, 0.5f);
                ShowChapterOneHud(true, assemblyPage.Hint);
            }
            else
                ShowChapterOneHud(false);
            if (thinkingPage != null)
            {
                audio?.PlayBgm(ArAudioManager.BgmTrack.C2Forest, 0.5f);
                audio?.SetChapterTwoForestBlend(thinkingPage.ThinkingLevel / (float)Mathf.Max(1, thinkingPage.MaxThinkingLevel));
                thinkingPage.ThinkingChanged += OnThinkingChanged;
                thinkingPage.DragGuideChanged += SetChapterTwoDragGuide;
                ShowChapterTwoHud(true, thinkingPage.ThinkingLevel, thinkingPage.MaxThinkingLevel, thinkingPage.ShowDragGuide);
            }
            else
            {
                ShowChapterTwoHud(false);
            }
        }

        private void OnGuidedRewardReady(bool ready)
        {
            if (thinkingPage != null)
            {
                ShowRewardBanner(false);
                return;
            }
            ShowRewardBanner(ready, guidedPage?.RewardCaption);
        }

        private void StopCamera()
        {
            ArAudioManager.Instance?.StopArLoops();
            ArAudioManager.Instance?.StopVoice();
            if (guidedPage != null)
            {
                guidedPage.HintChanged -= ShowChapterHint;
                guidedPage.RewardReadyChanged -= OnGuidedRewardReady;
            }
            if (thinkingPage != null)
            {
                thinkingPage.ThinkingChanged -= OnThinkingChanged;
                thinkingPage.DragGuideChanged -= SetChapterTwoDragGuide;
            }
            guidedPage = null;
            assemblyPage = null;
            thinkingPage = null;
            ShowRewardBanner(false);
            ShowChapterOneHud(false);
            ShowChapterTwoHud(false);
            if (scanStart != null)
            {
                StopCoroutine(scanStart);
                scanStart = null;
            }
            if (!bookScanner) return;
            bookScanner.VisibilityChanged -= OnPageVisibilityChanged;
            bookScanner.MissionCompleted -= OnChapterMissionCompleted;
            bookScanner.gameObject.SetActive(false);
            Destroy(bookScanner.gameObject);
            bookScanner = null;
            if (previousCamera) previousCamera.enabled = true;
            previousCamera = null;
        }

        private void OnDisable()
        {
            FinishEntrance();
            FinishIntroCrossfade();
            FinishTabChange();
            StopCamera();
            PlayerPrefs.Save();
        }
    }

    internal sealed class FigmaTextButton : Button
    {
        private UiShape face, shadow;
        private Text label;
        private Color faceColor, shadowColor, outlineColor, labelColor;
        private Vector2 facePosition, labelPosition;
        private float depth, outlineWidth;
        private float pressBlend, pressTarget;
        private bool outlined;

        public void Initialize(RectTransform visual)
        {
            label = visual.Find("Nhãn").GetComponent<Text>();
            labelColor = label.color;
            labelPosition = label.rectTransform.anchoredPosition;
            face = visual.Find("Mặt nút")?.GetComponent<UiShape>();
            shadow = visual.Find("Bóng")?.GetComponent<UiShape>();
            if (face != null)
            {
                faceColor = face.color;
                shadowColor = shadow.color;
                outlineColor = face.border;
                outlineWidth = face.borderWidth;
                outlined = outlineWidth > 0;
                facePosition = face.rectTransform.anchoredPosition;
                depth = facePosition.y - shadow.rectTransform.anchoredPosition.y;
            }
            transition = Transition.None;
        }

        private void Update()
        {
            if (label == null || depth <= 0f || Mathf.Approximately(pressBlend, pressTarget))
                return;
            float speed = pressTarget > pressBlend ? 28f : 18f;
            pressBlend = Mathf.MoveTowards(pressBlend, pressTarget, Time.unscaledDeltaTime * speed);
            float ease = pressTarget > 0.5f ? pressBlend : 1f - Mathf.Pow(1f - pressBlend, 2f);
            Vector2 offset = Vector2.down * (depth * ease);
            label.rectTransform.anchoredPosition = labelPosition + offset;
            if (face != null)
                face.rectTransform.anchoredPosition = facePosition + offset;
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            if (label == null)
                return;

            bool pressed = state == SelectionState.Pressed;
            bool disabled = state == SelectionState.Disabled;
            pressTarget = pressed ? 1f : 0f;
            if (instant || !gameObject.activeInHierarchy)
            {
                pressBlend = pressTarget;
                label.rectTransform.anchoredPosition = labelPosition + Vector2.down * (depth * pressBlend);
                if (face != null)
                    face.rectTransform.anchoredPosition = facePosition + Vector2.down * (depth * pressBlend);
            }
            if (face == null)
                label.color = disabled ? new Color32(153, 153, 153, 255)
                    : pressed ? new Color32(96, 122, 38, 255) : labelColor;
            else
                label.color = disabled ? Color.white : labelColor;
            if (face == null)
                return;

            face.color = disabled ? new Color32(204, 204, 204, 255)
                : pressed ? (outlined ? new Color32(238, 255, 199, 255) : new Color32(146, 180, 69, 255)) : faceColor;
            face.border = disabled ? Color.clear
                : pressed && outlined ? new Color32(172, 209, 88, 255) : outlineColor;
            face.borderWidth = disabled ? 0 : outlineWidth;
            face.SetVerticesDirty();
            shadow.color = disabled ? new Color32(153, 153, 153, 255)
                : pressed ? new Color32(146, 180, 69, 255) : shadowColor;
        }
    }

    internal sealed class AgeWheel : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        private const float StepWidth = 60;
        private static readonly Color Neighbor = new Color32(163, 148, 125, 255);
        private RectTransform row;
        private Text[] labels;
        private Action<int> commit;
        private float position, dragStart, pointerStart, snapVelocity;
        private int target;
        private bool dragging, showEarlierAges;

        internal void Initialize(Text[] numbers, Action<int> onSelected)
        {
            row = (RectTransform)transform;
            labels = numbers;
            commit = onSelected;
        }

        internal void ResetPosition(int age)
        {
            target = age;
            position = age;
            snapVelocity = 0;
            dragging = false;
            showEarlierAges = age != 6;
            Render();
        }

        internal void Step(int delta)
        {
            target = Mathf.Clamp(target + delta, 3, 17);
            if (delta != 0)
                showEarlierAges = true;
            commit(target);
        }

        private void Update()
        {
            if (dragging || Mathf.Approximately(position, target))
                return;
            position = Mathf.SmoothDamp(position, target, ref snapVelocity, 0.12f, Mathf.Infinity, Time.unscaledDeltaTime);
            if (Mathf.Abs(position - target) < 0.002f)
                position = target;
            Render();
        }

        public void OnBeginDrag(PointerEventData data)
        {
            dragStart = position;
            pointerStart = LocalX(data.pressPosition, data.pressEventCamera);
            snapVelocity = 0;
            dragging = true;
            showEarlierAges = true;
            data.eligibleForClick = false;
        }

        public void OnDrag(PointerEventData data)
        {
            if (!dragging)
                return;
            float offset = LocalX(data.position, data.pressEventCamera) - pointerStart;
            position = Mathf.Clamp(dragStart - offset / StepWidth, 3, 17);
            target = Mathf.RoundToInt(position);
            commit(target);
            Render();
        }

        public void OnEndDrag(PointerEventData data)
        {
            OnDrag(data);
            dragging = false;
        }

        public void OnScroll(PointerEventData data)
        {
            float delta = Mathf.Abs(data.scrollDelta.x) > Mathf.Abs(data.scrollDelta.y)
                ? -data.scrollDelta.x : data.scrollDelta.y;
            if (!Mathf.Approximately(delta, 0))
                Step(delta > 0 ? 1 : -1);
        }

        private float LocalX(Vector2 point, Camera camera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(row, point, camera, out Vector2 local);
            return local.x;
        }

        private void Render()
        {
            for (int i = 0; i < labels.Length; i++)
            {
                Text label = labels[i];
                float relative = i + 3 - position;
                float distance = Mathf.Abs(relative);
                bool visible = distance < 3.6f && (showEarlierAges || relative >= 0);
                if (label.enabled != visible)
                    label.enabled = visible;
                if (!visible)
                    continue;
                float first = relative < 0 ? 76 : 66;
                float x = first * Mathf.Min(distance, 1) + 56 * Mathf.Max(0, distance - 1);
                float selected = 1 - Mathf.Clamp01(distance);
                label.rectTransform.anchoredPosition = new Vector2(201 + Mathf.Sign(relative) * x, -42 - selected * 2);
                label.fontSize = Mathf.RoundToInt(Mathf.Lerp(28, 45, selected));
                Color color = Color.Lerp(Neighbor, Color.white, selected);
                color.a = Mathf.Clamp01(1.35f - 0.35f * distance) * Mathf.Clamp01((3.6f - distance) / 0.6f);
                label.color = color;
            }
        }
    }

    /// <summary>
    /// Ensures legacy uGUI InputField always activates immediately on pointer-down, even when
    /// already selected-but-deactivated or when slight pointer jitter exceeds pixelDragThreshold.
    /// </summary>
    internal sealed class InputFieldTapHelper : MonoBehaviour, IPointerDownHandler, IPointerClickHandler
    {
        private InputField field;

        public void Initialize(InputField target) => field = target;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left)
                return;
            EnsureActive();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left)
                return;
            EnsureActive();
        }

        private void EnsureActive()
        {
            if (field == null || !field.interactable || !field.isActiveAndEnabled)
                return;
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != field.gameObject)
                EventSystem.current.SetSelectedGameObject(field.gameObject);
            if (!field.isFocused)
                field.ActivateInputField();
        }
    }
}
