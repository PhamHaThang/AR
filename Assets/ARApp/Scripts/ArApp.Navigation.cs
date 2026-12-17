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
        private static readonly string[] AvatarNames = { "Sóc", "Thỏ Hồng", "Mèo", "Chó", "Gấu Nâu", "Gấu Trúc" };
        private static readonly string[] StickerNames = { "Trạm thu phí", "Chó đồng hồ", "Xe của Milo", "Ong Đánh Vần" };
        private readonly Dictionary<ScreenId, Text> messages = new();
        private InputField registerPhone, registerPassword, confirmation, loginPhone, loginPassword, setupName, editName;
        private InputField authErrorField;
        private Text authErrorLabel;
        private Color normalAuthBorder;
        private Text homeName, homeAnimal, homeCount, profileName, profileAge, profileCount, editAge, settingsPhone;
        private Text wardrobeBalance, homeBalance;
        private Image avatarPreview, editPortrait, editFace, homePortrait, profilePortrait, outfitPreview, wardrobeCharacter;
        private Sprite homeRabbit, profileRabbit;
        private RectTransform editAvatarCard;
        private float portraitCenterX;
        private Image[] avatarChoices;
        private Sprite[] outfitSprites = new Sprite[5];
        private UiShape[] outfitFrames;
        private RectTransform outfitTabHighlight;
        private Image[] outfitTabIcons;
        private RectTransform[] wardrobeClothes;
        private RectTransform wardrobeEmptyTile;
        private Button[] outfitControls;
        private RectTransform scanGuide, notice;
        private RectTransform scanOverlay, scanBeam, scanTop, scanBottom;
        private static bool UseDeviceAR => !Application.isEditor && Application.isMobilePlatform;
        private BookPageScanner bookScanner;
        private Camera previousCamera;
        private Coroutine scanStart;
        private bool unreadOnly, editingAvatar;
        private Button registerSubmit, loginSubmit;
        private Image homeShirt, profileShirt, editShirt, avatarShirt;
        private int avatarBeforePicker;
        private int selectedAge, chosenAvatar, chosenAnswer = -1, chosenOutfit, outfitCategory;
        private int storedAge, storedAvatar, wornOutfit, ownedOutfits, coins, chapterStickerMask, inboxRead;
        private string displayName, phoneNumber;
        private Selectable returnFocus;
        private Coroutine introDelay;

        private void BindControls()
        {
            LoadAccounts();

            BindWelcome();
            BindProfile();
            BindLibrary();
            BindWardrobe();
            BindInbox();
            BindSettings();
            BindScan();

            foreach (var screen in new[] { ScreenId.Home, ScreenId.Guide, ScreenId.GuideNext,
                         ScreenId.Books, ScreenId.Stickers, ScreenId.Profile })
                BindTabs(screen);
        }

        private void BindWelcome()
        {
            var introButton = Hit(ScreenId.Intro, "Mở Rung Chuông Vàng", 0, 0, Width, Height, BeginOnboarding);
            introButton.GetComponent<ControlFeedback>().enabled = false;
            AppScreenLayout.Stretch((RectTransform)introButton.transform);
            var onboarding = new[]
            {
                (screen: ScreenId.OnboardingScan, next: ScreenId.OnboardingStory, advanceId: "3635:8719", skipId: "3635:8363"),
                (screen: ScreenId.OnboardingStory, next: ScreenId.OnboardingStickers, advanceId: "3635:8725", skipId: "3635:8397"),
                (screen: ScreenId.OnboardingStickers, next: ScreenId.Welcome, advanceId: "3635:8731", skipId: "3635:8423")
            };
            foreach (var page in onboarding)
            {
                Action advance = page.screen == ScreenId.OnboardingStickers
                    ? () => FinishOnboarding(false) : () => Open(page.next);
                TextButton(page.screen, page.advanceId, "Tiếp tục", advance);

                // Keep original green "Bỏ qua" text on an airy, borderless-feel translucent frosted-white capsule
                // (no heavy 3D bevel, no chevron) so the green text stays crisp across blue, pink, and lime screens.
                var skipText = GetGraphic<Text>(page.screen, page.skipId);
                UiShape skipGlass = null;
                if (skipText != null)
                {
                    skipText.color = new Color32(82, 108, 28, 255); // Original DeepGreen family, slightly richer for crisp legibility
                    skipText.fontSize = 15;
                    skipText.alignment = TextAnchor.MiddleCenter;
                    var skipRt = skipText.rectTransform;
                    skipRt.sizeDelta = new Vector2(74, 30);
                    skipRt.anchoredPosition = new Vector2(347, -74);

                    // Clean flat frosted-white backdrop right behind the green text (no 3D shadow/bevel)
                    skipGlass = Shape((RectTransform)skipRt.parent, "Nền kính bỏ qua",
                        new Rect(310, 59, 74, 30),
                        new Color(1f, 1f, 1f, 0.80f), 15f,
                        new Color(1f, 1f, 1f, 0.95f), 1.2f);
                    skipGlass.rectTransform.SetSiblingIndex(skipRt.GetSiblingIndex());
                    skipGlass.rectTransform.anchorMin = skipRt.anchorMin;
                    skipGlass.rectTransform.anchorMax = skipRt.anchorMax;
                    skipGlass.rectTransform.anchoredPosition = skipRt.anchoredPosition;
                }

                var skip = Hit(page.screen, "Bỏ qua", 306, 50, 82, 48, () => FinishOnboarding(true));
                skip.GetComponent<ControlFeedback>().enabled = false;
                skip.targetGraphic = skipGlass != null ? (Graphic)skipGlass : skipText;
                var colors = skip.colors;
                colors.highlightedColor = colors.selectedColor = new Color32(236, 244, 224, 255);
                colors.pressedColor = new Color32(215, 230, 194, 255);
                colors.fadeDuration = 0.09f;
                skip.colors = colors;
                skip.transition = Selectable.Transition.ColorTint;
            }

            TextButton(ScreenId.Welcome, "welcome-create", "Tạo tài khoản", () => Open(ScreenId.Register));
            TextButton(ScreenId.Welcome, "welcome-login", "Đăng nhập", () => Open(ScreenId.Login));

            registerPhone = Field(ScreenId.Register, "3324:10676", "Số điện thoại", 16,
                InputField.ContentType.Custom, 15);
            registerPassword = Field(ScreenId.Register, "3324:10679", "Mật khẩu", 16,
                InputField.ContentType.Password, 64);
            confirmation = Field(ScreenId.Register, "3324:10704", "Nhập lại mật khẩu", 16,
                InputField.ContentType.Password, 64);
            PasswordToggle(ScreenId.Register, registerPassword, "I3324:10679;3069:7815");
            PasswordToggle(ScreenId.Register, confirmation, "I3324:10704;3069:7815");
            registerSubmit = TextButton(ScreenId.Register, "3324:10467", "Tạo tài khoản", () => SubmitAuth(true));
            TextButton(ScreenId.Register, "3324:10472", "Đăng nhập", () => Replace(ScreenId.Login));
            AddBack(ScreenId.Register, 22);

            loginPhone = Field(ScreenId.Login, "3336:11114", "Số điện thoại", 16,
                InputField.ContentType.Custom, 15);
            loginPassword = Field(ScreenId.Login, "3336:11117", "Mật khẩu", 16,
                InputField.ContentType.Password, 64);
            PasswordToggle(ScreenId.Login, loginPassword, "I3336:11117;3069:7815");
            loginSubmit = TextButton(ScreenId.Login, "3336:11121", "Đăng nhập", () => SubmitAuth(false));
            TextButton(ScreenId.Login, "3336:11110", "Tạo tài khoản", () => Replace(ScreenId.Register));
            AddBack(ScreenId.Login, 22);
            foreach (var field in new[] { registerPhone, registerPassword, confirmation, loginPhone, loginPassword })
                field.onValueChanged.AddListener(_ =>
                {
                    if (authErrorField != null && AuthError(authErrorField) == null)
                        ClearAuthError();
                });
            BindAuthMascots();

            setupName = Field(ScreenId.Name, "3249:10835", "Nhập tên của bé", 16,
                InputField.ContentType.Standard, 26);
            TextButton(ScreenId.Name, "3249:10054", "Tiếp tục", () =>
            {
                if (string.IsNullOrWhiteSpace(setupName.text))
                {
                    ArAudioManager.Instance?.PlayErrorShake();
                    ShowMessage(ScreenId.Name, "Bé nhập tên của mình nhé.");
                }
                else
                    Open(ScreenId.Age);
            });
            AddBack(ScreenId.Name, 22);
            AddMessageBelow(ScreenId.Name, (RectTransform)setupName.transform, leftAligned: true);

            TextButton(ScreenId.Age, "3249:11114", "Tiếp tục", () => Open(ScreenId.Avatar));
            AddBack(ScreenId.Age, 22);
            TextButton(ScreenId.Age, "3249:11115", "Nút quay lại", Back);
            AddAgePicker(ScreenId.Age);

            TextButton(ScreenId.Avatar, "3279:4211", "Tiếp tục", AcceptAvatar);
            AddBack(ScreenId.Avatar, 22);
            TextButton(ScreenId.Avatar, "3279:4212", "Nút quay lại", Back);
            avatarPreview = GetGraphic<Image>(ScreenId.Avatar, "I3286:7568;3286:5046");
            avatarShirt = CreateShirtLayer(avatarPreview);
            avatarChoices = new Image[6];
            for (int i = 0; i < AvatarNames.Length; i++)
            {
                int choice = i;
                avatarChoices[i] = GetGraphic<Image>(ScreenId.Avatar, $"avatar-portrait-{i}");
                ButtonOn(avatarGrid, AvatarNames[i], AvatarCardBounds(i), () =>
                {
                    bool changed = chosenAvatar != choice;
                    chosenAvatar = choice;
                    RefreshAvatar();
                    if (changed && avatarPreview != null)
                        PlayPop(avatarPreview.rectTransform, 0.92f, 1.055f, 0.22f);
                }, ScreenId.Avatar);
            }
        }

        private void BindProfile()
        {
            Hit(ScreenId.Home, "Cài đặt", 336, 62, 50, 50, () => Open(ScreenId.Settings));
            Hit(ScreenId.Home, "Hộp thư", 280, 62, 48, 50, () => Open(ScreenId.Inbox));
            Hit(ScreenId.Home, "Quét ngay", 16, 369, 370, 196, () => Open(ScreenId.Scan), true);
            Hit(ScreenId.Home, "Hướng dẫn quét AR", 16, 589, 370, 109, () => Open(ScreenId.Guide), true);
            ButtonOn(firstHomeBook, "Trạm thu phí quái lạ", new Rect(0, 0, 120, 160), OpenBook);
            Hit(ScreenId.Home, "Xem tất cả", 246, 970, 132, 62, () => Open(ScreenId.Books), true);
            Hit(ScreenId.Home, "Hồ sơ", 16, 149, 370, 196, () => Open(ScreenId.Profile), true);
            Hit(ScreenId.Home, "Cửa hàng trang phục", 119, 66, 44, 44, () => OpenWardrobe());

            Hit(ScreenId.Profile, "Chỉnh sửa thông tin", 328, 164, 55, 49, () =>
            {
                chosenAvatar = storedAvatar;
                Open(ScreenId.EditProfile);
            }, true);
            Hit(ScreenId.Profile, "Cửa hàng trang phục", 16, 364, 370, 109, OpenWardrobe, true);
            Hit(ScreenId.Profile, "Sticker gần đây", 16, 494, 370, 123, () => Open(ScreenId.Stickers), true);
            Hit(ScreenId.Profile, "Sách của tôi", 19, 669, 122, 156, OpenBook, true);
            Hit(ScreenId.Profile, "Thêm sách", 145, 675, 112, 149, () => Open(ScreenId.Scan), true);
            Hit(ScreenId.Profile, "Cài đặt", 336, 62, 50, 50, () => Open(ScreenId.Settings));
            Hit(ScreenId.Profile, "Hộp thư", 280, 62, 48, 50, () => Open(ScreenId.Inbox));

            homeName = GetGraphic<Text>(ScreenId.Home, "home-name");
            homeAnimal = GetGraphic<Text>(ScreenId.Home, "home-animal");
            homeCount = GetGraphic<Text>(ScreenId.Home, "home-count");
            homeBalance = GetGraphic<Text>(ScreenId.Home, "home-balance");
            profileName = GetGraphic<Text>(ScreenId.Profile, "profile-name");
            profileAge = GetGraphic<Text>(ScreenId.Profile, "profile-age");
            profileCount = GetGraphic<Text>(ScreenId.Profile, "profile-count");
            homePortrait = GetGraphic<Image>(ScreenId.Home, "I3243:2309;3243:2091;3174:1127");
            profilePortrait = GetGraphic<Image>(ScreenId.Profile, "profile-portrait");
            homeShirt = CreateShirtLayer(homePortrait);
            profileShirt = CreateShirtLayer(profilePortrait);
            homeRabbit = homePortrait.sprite;
            profileRabbit = profilePortrait.sprite;
            portraitCenterX = homePortrait.rectTransform.anchoredPosition.x;
            editPortrait = GetGraphic<Image>(ScreenId.EditProfile, "3585:7113");
            var editCard = Shape(editPortrait.rectTransform, "Thẻ nhân vật", new Rect(0, 10.5f, 147, 140), SettingsShadow, 26.25f);
            editAvatarCard = editCard.rectTransform;
            var face = Shape(editCard.rectTransform, "Khung", new Rect(0, -10.5f, 147, 140),
                Color.white, 26.25f, new Color32(255, 239, 198, 255), 6.5625f);
            var photo = Shape(face.rectTransform, "Vùng ảnh", new Rect(6.56f, 6.56f, 133.88f, 126.88f), Color.white, 19.69f);
            photo.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            editFace = Place(photo.rectTransform, "Chân dung", new Rect(0, 0, 133.88f, 126.88f)).gameObject.AddComponent<Image>();
            editFace.raycastTarget = false;
            editShirt = CreateShirtLayer(editFace);
            editName = Field(ScreenId.EditProfile, "3585:7165", "", 18,
                InputField.ContentType.Standard, 26);
            editName.textComponent.font = mediumFont;
            editAge = Label(Root(ScreenId.EditProfile), "Tuổi hiện tại", new Rect(46, 545, 91, 56), "", 18, FieldInk, TextAnchor.MiddleLeft);
            editAge.font = mediumFont;
            Hit(ScreenId.EditProfile, "Tuổi", 24, 545, 165, 56, OpenAgeMenu);
            TextButton(ScreenId.EditProfile, "3585:7175", "Đổi nhân vật", () =>
            {
                editingAvatar = true;
                avatarBeforePicker = chosenAvatar;
                Open(ScreenId.Avatar);
            });
            TextButton(ScreenId.EditProfile, "3585:7157", "Hủy", Back);
            TextButton(ScreenId.EditProfile, "3585:7150", "Lưu", SaveEditedProfile);
            AddBack(ScreenId.EditProfile);
            AddMessageBelow(ScreenId.EditProfile, (RectTransform)editName.transform, leftAligned: true);
        }

        private void BindLibrary()
        {
            for (int i = 0; i < 2; i++)
            {
                var screen = i == 0 ? ScreenId.Guide : ScreenId.GuideNext;
                var next = i == 0 ? ScreenId.GuideNext : ScreenId.Guide;
                Hit(screen, "Trang hướng dẫn trước", 106, 650, 62, 65, () => Display(next, -1));
                Hit(screen, "Trang hướng dẫn sau", 227, 650, 62, 65, () => Display(next, 1));
            }
            Hit(ScreenId.Books, "Trạm thu phí quái lạ", 16, 149, 177, 272, OpenBook);
            Hit(ScreenId.Books, "Quét bìa sách", 209, 149, 177, 242, () => Open(ScreenId.Scan));
            AddBack(ScreenId.Stickers);
            Hit(ScreenId.Stickers, "Bài kiểm tra cuối sách", 16, 130, 370, 150, () => Open(ScreenId.Quiz));
            BindChapterStickers();

            for (int i = 0; i < quizChoices.Length; i++)
            {
                int answer = i;
                Hit(ScreenId.Quiz, $"Chọn đáp án {(char)('A' + i)}", QuizChoiceBounds(i), () =>
                {
                    chosenAnswer = answer;
                    PaintQuizChoices(chosenAnswer);
                    PlayPop((RectTransform)quizChoices[answer].face.transform.parent, 0.96f, 1.035f, 0.18f);
                });
            }
            TextButton(ScreenId.Quiz, "3418:9180", "Kiểm tra", CheckAnswer);
            AddBack(ScreenId.Quiz);
            AddMessageBetween(ScreenId.Quiz, LayerAt(ScreenId.Quiz, "quiz-card-shadow"),
                (RectTransform)quizChoices[0].face.transform.parent);
            TextButton(ScreenId.GrandPrize, "grand-ok", "OK", () => Open(ScreenId.Stickers, true));
            AddBack(ScreenId.GrandPrize, navigate: () => Open(ScreenId.Stickers, true));
        }

        private void OpenBook()
        {
            ArAudioManager.Instance?.PlayPageTurn();
            Open(ScreenId.Stickers);
        }

        private void BindTabs(ScreenId screen)
        {
            AddFooterBleed(screen, new Color32(251, 255, 241, 255));
            AddTabHit(screen, "Trang chủ", 7, 775, 70, 72, ScreenId.Home);
            AddTabHit(screen, "Hướng dẫn", 80, 775, 75, 72, ScreenId.Guide);
            Button scan = Hit(screen, "Quét AR", 159, 733, 85, 113, () => Open(ScreenId.Scan));
            UseSpriteStates(scan, GetGraphic<Image>(screen, "nav-scan-icon"), scanPressed);
            AddTabHit(screen, "Bộ sưu tập", 247, 775, 79, 72, ScreenId.Books);
            AddTabHit(screen, "Tài khoản", 327, 775, 69, 72, ScreenId.Profile);
        }

        private void AddTabHit(ScreenId screen, string name, float x, float y, float w, float h, ScreenId target)
        {
            Button tab = Hit(screen, name, x, y, w, h, () =>
            {
                if (current == target)
                    return;
                if (target == ScreenId.Guide && current == ScreenId.GuideNext)
                    return;
                Open(target, true);
            });
            tab.GetComponent<ControlFeedback>().enabled = false;
        }

        private void Open(ScreenId screen, bool clearHistory = false)
        {
            if (clearHistory)
                history.Clear();
            else if (screen != current)
                history.Push(current);
            Display(screen);
        }

        private void Replace(ScreenId screen) => Display(screen);

#if UNITY_EDITOR
        public void PreviewScreenInPlayMode(ScreenId screen)
        {
            if (!Application.isPlaying)
                return;

            CloseNotice();
            if (screen == ScreenId.EditProfile)
                chosenAvatar = storedAvatar;
            Open(screen, true);
            if (introDelay != null)
            {
                StopCoroutine(introDelay);
                introDelay = null;
            }
        }
#endif

        private void Back()
        {
            if (notice != null)
            {
                CloseNotice();
                return;
            }

            if (current == ScreenId.Avatar && editingAvatar)
            {
                chosenAvatar = avatarBeforePicker;
                editingAvatar = false;
            }
            if (current == ScreenId.Name)
                registrationDraft = null;

            if (history.Count > 0)
                Display(history.Pop());
            else if (current != ScreenId.Home && current != ScreenId.Intro && current != ScreenId.Welcome)
                Display(activeAccount != null ? ScreenId.Home : ScreenId.Welcome);
        }

        private void Display(ScreenId screen, int direction = 1)
        {
            FinishEntrance();
            if (screen != current && (current == ScreenId.Login || current == ScreenId.Register))
                LeaveAuthScreen();
            ClearAuthError();
            if (current == ScreenId.Scan && screen != ScreenId.Scan)
                StopCamera();
            if (introDelay != null)
            {
                StopCoroutine(introDelay);
                introDelay = null;
            }
            var previous = current;
            FinishIntroCrossfade();
            bool crossfadeFromIntro = previous == ScreenId.Intro && screen != ScreenId.Intro;
            if (!crossfadeFromIntro)
                Root(current).gameObject.SetActive(false);
            current = screen;
            Root(current).gameObject.SetActive(true);
            PlayEntrance(screen, direction);
            if (crossfadeFromIntro)
                StartIntroCrossfade();
            StartTabChange(previous, screen);
            deviceBackground.color = screen == ScreenId.Scan ? Color.clear : ViewFor(screen).pageColor;
            currentFrame = Time.frameCount;
            if (messages.TryGetValue(screen, out Text message))
                message.text = "";

            var audio = ArAudioManager.Instance;
            if (audio != null)
            {
                if ((previous == ScreenId.Guide && screen == ScreenId.GuideNext) ||
                    (previous == ScreenId.GuideNext && screen == ScreenId.Guide))
                    audio.PlayPageTurn();

                switch (screen)
                {
                    case ScreenId.Intro:
                        audio.PlayBgm(ArAudioManager.BgmTrack.MenuCalm, 0.8f);
                        break;
                    case ScreenId.Quiz:
                        audio.PlayBgm(ArAudioManager.BgmTrack.Quiz, 0.45f);
                        break;
                    case ScreenId.GrandPrize:
                        audio.PlayBgm(ArAudioManager.BgmTrack.MenuCalm, 0.5f);
                        if (previous != ScreenId.Quiz)
                            audio.PlayGrandPrizeBell();
                        break;
                    case ScreenId.Scan:
                        audio.PlayBgm(ArAudioManager.BgmTrack.ScanAmbient, 0.5f);
                        break;
                    default:
                        audio.PlayBgm(ArAudioManager.BgmTrack.MenuCalm, 0.6f);
                        break;
                }
            }

            switch (screen)
            {
                case ScreenId.Intro:
                    introDelay = StartCoroutine(AutoStart());
                    break;
                case ScreenId.Login:
                case ScreenId.Register:
                    ResetAuthMascot(screen, immediate: true);
                    break;
                case ScreenId.Home:
                case ScreenId.Profile:
                    RefreshProfile();
                    break;
                case ScreenId.EditProfile:
                    if (previous != ScreenId.Avatar)
                    {
                        editName.SetTextWithoutNotify(displayName);
                        selectedAge = storedAge;
                    }
                    editAge.text = selectedAge.ToString();
                    editPortrait.enabled = chosenAvatar == 1 && wornOutfit == 0;
                    editAvatarCard.gameObject.SetActive(!editPortrait.enabled);
                    editFace.sprite = wornOutfit == 0 ? avatarChoices[chosenAvatar].sprite : avatarPoses[chosenAvatar];
                    editFace.preserveAspect = true;
                    DressPortrait(editShirt, chosenAvatar, wornOutfit);
                    break;
                case ScreenId.Age:
                    RefreshAge();
                    break;
                case ScreenId.Avatar:
                    RefreshAvatar();
                    break;
                case ScreenId.Inbox:
                    RefreshInbox();
                    break;
                case ScreenId.Books:
                case ScreenId.Stickers:
                    RefreshCollection(screen);
                    break;
                case ScreenId.Wardrobe:
                    RefreshWardrobe();
                    break;
                case ScreenId.Settings:
                    settingsPhone.text = string.IsNullOrEmpty(phoneNumber) ? "Chưa cập nhật" : phoneNumber;
                    break;
                case ScreenId.Quiz:
                    chosenAnswer = -1;
                    PaintQuizChoices(chosenAnswer);
                    break;
                case ScreenId.Scan:
                    if (!bookScanner)
                    {
                        OnPageVisibilityChanged(null);
                        if (!UseDeviceAR) ShowMessage(screen, "Chạm vào ảnh để thử nhận diện");
                        if (UseDeviceAR && scanStart == null)
                            scanStart = StartCoroutine(StartCamera());
                        else if (!UseDeviceAR)
                            OpenBookScanner(true);
                    }
                    break;
            }

            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
                if (Gamepad.current != null && firstControl.TryGetValue(screen, out Selectable next))
                    next.Select();
            }
        }

        private IEnumerator AutoStart()
        {
            // Wait for startup warmup + full layered Intro reveal (~1.42s) + ~2.6s hold before crossfading out
            yield return null;
            yield return null;
            float waited = 0f;
            while (waited < 4.0f && current == ScreenId.Intro)
            {
                waited += Mathf.Min(Time.unscaledDeltaTime, 0.033f);
                yield return null;
            }
            introDelay = null;
            BeginOnboarding();
        }

        private void BeginOnboarding()
        {
            if (current != ScreenId.Intro)
                return;
            bool alreadySeen = !Application.isEditor && PlayerPrefs.GetInt(Prefs + "Onboarded") == 1;
            ScreenId next = alreadySeen ? ScreenId.Welcome : ScreenId.OnboardingScan;
            Open(next, true);
        }

        private void FinishOnboarding(bool skipped)
        {
            bool signedIn = activeAccount != null;
            Open(signedIn ? ScreenId.Home : ScreenId.Welcome, skipped || signedIn);
        }

        private string AuthError(InputField field)
        {
            if (field == confirmation)
                return field.text == registerPassword.text ? null : "Hai mật khẩu chưa trùng khớp.";
            if (field == registerPassword || field == loginPassword)
                return field.text.Length >= 6 ? null : "Mật khẩu cần ít nhất 6 ký tự.";
            return NormalizePhone(field.text) == null ? "Số điện thoại cần từ 9 đến 12 chữ số." : null;
        }

        private bool ShowAuthErrorIfInvalid(InputField field, string error = null)
        {
            error ??= AuthError(field);
            if (error == null)
                return false;

            var face = (UiShape)field.targetGraphic;
            normalAuthBorder = face.border;
            face.border = Warning;
            face.SetVerticesDirty();
            authErrorField = field;
            Rect bounds = new Rect(0, face.rectTransform.rect.height, face.rectTransform.rect.width, 23);
            if (authErrorLabel == null)
                authErrorLabel = Label(face.rectTransform, "Lỗi nhập liệu", bounds, error, 13, Warning, TextAnchor.MiddleLeft);
            else
            {
                authErrorLabel.rectTransform.SetParent(face.rectTransform, false);
                AppScreenLayout.Position(authErrorLabel.rectTransform, face.rectTransform, bounds);
                authErrorLabel.text = error;
                authErrorLabel.enabled = true;
            }
            PlayWiggle(face.rectTransform, 5f, 0.24f);
            ArAudioManager.Instance?.PlayErrorShake();
            OnAuthMascotError();
            return true;
        }

        private void ClearAuthError()
        {
            if (authErrorField == null)
                return;
            var face = (UiShape)authErrorField.targetGraphic;
            face.border = normalAuthBorder;
            face.SetVerticesDirty();
            authErrorLabel.enabled = false;
            authErrorField = null;
        }

        private void AcceptAvatar()
        {
            if (editingAvatar)
            {
                editingAvatar = false;
                Back();
                return;
            }
            if (registrationDraft == null)
                return;
            LocalAccount account = registrationDraft;
            account.name = setupName.text.Trim();
            account.age = selectedAge;
            account.avatar = chosenAvatar;
            if (HasLegacyProfile(account.phone))
                ImportLegacyProgress(account);
            accounts.users.Add(account);
            registrationDraft = null;
            CompleteSignIn(account);
        }

        private void SaveEditedProfile()
        {
            if (string.IsNullOrWhiteSpace(editName.text))
            {
                ArAudioManager.Instance?.PlayErrorShake();
                ShowMessage(ScreenId.EditProfile, "Bé nhập tên của mình nhé.");
                return;
            }
            displayName = editName.text.Trim();
            storedAge = selectedAge;
            storedAvatar = chosenAvatar;
            SaveAccount();
            Back();
        }

        private void RefreshProfile()
        {
            homeName.text = profileName.text = displayName;
            homeAnimal.text = AvatarNames[storedAvatar];
            profileAge.text = $"{storedAge} tuổi • {AvatarNames[storedAvatar]}";
            homeCount.text = profileCount.text = $"{StickerCount} sticker";
            RefreshRecentStickers();
            homeBalance.text = coins.ToString();
            ApplyProfilePortrait(homePortrait, homeRabbit, homeShirt);
            ApplyProfilePortrait(profilePortrait, profileRabbit, profileShirt);
        }

        private void RefreshCollection(ScreenId screen)
        {
            int total = StickerLayerIds.Length;
            int count = StickerCount;
            if (screen == ScreenId.Stickers) PaintStickerCards();
            var label = GetGraphic<Text>(screen, "collection-count");
            label.text = $"{count}/{total}";
            var track = LayerAt(screen, "collection-track");
            var progress = LayerAt(screen, "collection-progress");
            AnimateProgressBar(progress, track, count / (float)total, 0.38f);
        }

        private void RefreshAvatar()
        {
            avatarPreview.sprite = avatarPoses[chosenAvatar];
            avatarPreview.preserveAspect = true;
            DressPortrait(avatarShirt, chosenAvatar, editingAvatar ? wornOutfit : 0);
            for (int i = 0; i < avatarBorders.Length; i++)
                PaintAvatarCard(i, i == chosenAvatar);
        }

        private void ApplyProfilePortrait(Image image, Sprite rabbit, Image shirt)
        {
            bool original = storedAvatar == 1 && wornOutfit == 0;
            image.sprite = original ? rabbit : avatarPoses[storedAvatar];
            // All six poses share the rabbit's baseline. The squirrel's tail makes its
            // visible silhouette about 13 design pixels left of the sprite's center.
            Vector2 position = image.rectTransform.anchoredPosition;
            position.x = portraitCenterX + (storedAvatar == 0 ? 13 : 0);
            image.rectTransform.anchoredPosition = position;
            image.preserveAspect = !original;
            DressPortrait(shirt, storedAvatar, wornOutfit);
        }

        private T GetGraphic<T>(ScreenId screen, string layer) where T : Graphic
        {
            return LayerAt(screen, layer)?.GetComponent<T>();
        }

        private void CheckAnswer()
        {
            if (chosenAnswer != 1)
            {
                ArAudioManager.Instance?.PlayQuizResult(false);
                ShowMessage(ScreenId.Quiz, chosenAnswer < 0 ? "Chọn một đáp án nhé." : "Thử chọn đáp án khác nhé!");
                if (chosenAnswer >= 0 && chosenAnswer < quizChoices.Length)
                    PlayWiggle((RectTransform)quizChoices[chosenAnswer].face.transform.parent, 6f, 0.26f);
                return;
            }
            ArAudioManager.Instance?.PlayQuizResult(true);
            if (activeAccount != null && !activeAccount.quizComplete)
            {
                coins += defaults.quizReward;
                activeAccount.quizComplete = true;
                SaveAccount();
            }
            Open(ScreenId.GrandPrize);
        }

        private void AddBack(ScreenId screen, float x = 16, Action navigate = null)
        {
            Button button = Hit(screen, "Quay lại", x, 60, 48, 52, navigate ?? Back);
            foreach (Image image in Root(screen).GetComponentsInChildren<Image>(true))
            {
                if (image.sprite == null || image.sprite.name != "back")
                    continue;
                UseSpriteStates(button, image, backPressed, backDisabled);
                break;
            }
        }

        private bool swipeTracking;
        private Vector2 swipeStartPos;
        private double swipeStartTime;

        private void HandleSwipeNavigation()
        {
            if (notice != null || (current != ScreenId.Intro && current != ScreenId.OnboardingScan && current != ScreenId.OnboardingStory
                && current != ScreenId.OnboardingStickers && current != ScreenId.Guide && current != ScreenId.GuideNext))
            {
                swipeTracking = false;
                return;
            }

            var pointer = Pointer.current;
            if (pointer == null)
                return;

            if (pointer.press.wasPressedThisFrame)
            {
                swipeStartPos = pointer.position.ReadValue();
                swipeStartTime = Time.unscaledTimeAsDouble;
                swipeTracking = true;
                return;
            }

            if (!swipeTracking)
                return;

            Vector2 delta = pointer.position.ReadValue() - swipeStartPos;
            float absX = Mathf.Abs(delta.x);
            float absY = Mathf.Abs(delta.y);
            float minSwipe = Mathf.Max(42f, Screen.width * 0.10f);
            float instantSwipe = Mathf.Max(95f, Screen.width * 0.24f);
            bool released = pointer.press.wasReleasedThisFrame;
            bool elapsedOk = (Time.unscaledTimeAsDouble - swipeStartTime) < 0.85;

            if ((released && elapsedOk && absX >= minSwipe && absX > absY * 1.3f) ||
                (!released && pointer.press.isPressed && absX >= instantSwipe && absX > absY * 1.5f))
            {
                swipeTracking = false;
                if (EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(null);
                OnHorizontalSwipe(delta.x < 0 ? 1 : -1);
                return;
            }

            if (released || !pointer.press.isPressed)
                swipeTracking = false;
        }

        private void OnHorizontalSwipe(int dir)
        {
            switch (current)
            {
                case ScreenId.Intro:
                    if (dir > 0) BeginOnboarding();
                    break;
                case ScreenId.OnboardingScan:
                    if (dir > 0) Open(ScreenId.OnboardingStory);
                    else PlayWiggle(LayerAt(ScreenId.OnboardingScan, "3635:8389"), 5f, 0.22f);
                    break;
                case ScreenId.OnboardingStory:
                    if (dir > 0) Open(ScreenId.OnboardingStickers);
                    else
                    {
                        if (history.Count > 0 && history.Peek() == ScreenId.OnboardingScan)
                            history.Pop();
                        Display(ScreenId.OnboardingScan, -1);
                    }
                    break;
                case ScreenId.OnboardingStickers:
                    if (dir > 0) FinishOnboarding(false);
                    else
                    {
                        if (history.Count > 0 && history.Peek() == ScreenId.OnboardingStory)
                            history.Pop();
                        Display(ScreenId.OnboardingStory, -1);
                    }
                    break;
                case ScreenId.Guide:
                    Display(ScreenId.GuideNext, dir);
                    break;
                case ScreenId.GuideNext:
                    Display(ScreenId.Guide, dir);
                    break;
            }
        }

        private void HandleInput()
        {
            if (Time.frameCount == currentFrame)
                return;
            HandleSwipeNavigation();
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true || Gamepad.current?.buttonEast.wasPressedThisFrame == true)
            {
                if (EventSystem.current?.currentSelectedGameObject?.GetComponent<InputField>()?.isFocused != true)
                {
                    Back();
                    ArAudioManager.Instance?.PlayButtonTap();
                }
            }
            if (Keyboard.current?.tabKey.wasPressedThisFrame == true)
            {
                var root = notice == null ? Root(current) : notice;
                var options = Array.FindAll(root.GetComponentsInChildren<Selectable>(), item => item.interactable);
                if (options.Length > 0 && EventSystem.current != null)
                {
                    int direction = Keyboard.current.shiftKey.isPressed ? -1 : 1;
                    int selected = Array.FindIndex(options, item => item.gameObject == EventSystem.current.currentSelectedGameObject);
                    if (selected < 0)
                        selected = direction > 0 ? -1 : 0;
                    options[(selected + direction + options.Length) % options.Length].Select();
                }
            }
        }
    }
}
