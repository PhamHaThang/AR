using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace RungChuongVang
{
    public sealed partial class ArApp
    {
        [Serializable]
        private sealed class LocalAccount
        {
            public string phone, salt, verifier, name;
            public int age, avatar, outfit, owned, balance, stickers, chapterStickerMask, read;
            public bool quizComplete;
        }

        [Serializable]
        private sealed class LocalAccounts
        {
            public List<LocalAccount> users = new();
            public string session;
            public bool legacyImported;
            public bool defaultAccountInitialized;
            public LocalAccount Find(string phone) => users.Find(user => user.phone == phone);
        }

        private string accountStoreKey = Prefs + "Accounts.v1";
        private LocalAccounts accounts;
        private LocalAccount activeAccount, registrationDraft;
        private int authGeneration;
        private bool authBusy;
        private Action resetPasswordFields;

        private void LeaveAuthScreen()
        {
            ++authGeneration;
            authBusy = false;
            var button = current == ScreenId.Register ? registerSubmit : loginSubmit;
            button.interactable = true;
            button.transform.parent.Find("Nhãn").GetComponent<Text>().text =
                current == ScreenId.Register ? "Tạo tài khoản" : "Đăng nhập";
            resetPasswordFields();
            ResetAuthMascot(current, immediate: true);
        }

        internal static string NormalizePhone(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            string value = input.Trim().Replace(" ", "");
            bool international = value.StartsWith("+", StringComparison.Ordinal);
            if (international)
                value = value.Substring(1);
            if (value.Length < 9 || value.Length > 12)
                return null;
            foreach (char c in value)
                if (c < '0' || c > '9')
                    return null;
            if (value.StartsWith("84", StringComparison.Ordinal) && value.Length == 11)
                return "0" + value.Substring(2);
            return international ? "+" + value : value;
        }

        internal static string NewSalt()
        {
            byte[] bytes = new byte[16];
            using var random = RandomNumberGenerator.Create();
            random.GetBytes(bytes);
            return Convert.ToBase64String(bytes);
        }

        private static Task<byte[]> DerivePassword(string password, string salt) =>
            Task.Run(() => HashPassword(password, salt));

        internal static byte[] HashPassword(string password, string salt)
        {
            using var kdf = new Rfc2898DeriveBytes(Encoding.UTF8.GetBytes(password),
                Convert.FromBase64String(salt), 600000, HashAlgorithmName.SHA256);
            return kdf.GetBytes(32);
        }

        private static bool Matches(byte[] hash, LocalAccount account) =>
            CryptographicOperations.FixedTimeEquals(hash, Convert.FromBase64String(account.verifier));

        private void LoadAccounts()
        {
            accounts = PlayerPrefs.HasKey(accountStoreKey)
                ? JsonUtility.FromJson<LocalAccounts>(PlayerPrefs.GetString(accountStoreKey)) : new LocalAccounts();
            if (!accounts.defaultAccountInitialized)
            {
                string defaultPhone = NormalizePhone(defaults.demoPhone);
                if (defaultPhone != null && accounts.Find(defaultPhone) == null && !HasLegacyProfile(defaultPhone))
                {
                    var demo = NewAccount(defaultPhone, defaults.demoSalt, defaults.demoVerifier);
                    demo.name = defaults.demoName;
                    demo.age = defaults.demoAge;
                    demo.avatar = (int)defaults.demoAvatar;
                    accounts.users.Add(demo);
                }
                accounts.defaultAccountInitialized = defaultPhone != null;
                WriteAccounts();
            }
            LoadAccount(accounts.Find(accounts.session));
        }

        private LocalAccount NewAccount(string phone, string salt, string verifier) => new()
        {
            phone = phone, salt = salt, verifier = verifier, age = defaults.startingAge,
            avatar = (int)defaults.startingAvatar, outfit = (int)defaults.startingShirt,
            owned = defaults.OwnedMask, balance = defaults.startingCoins,
            read = (int)defaults.readMail
        };

        private void LoadAccount(LocalAccount account)
        {
            activeAccount = account;
            displayName = account?.name ?? defaults.demoName;
            phoneNumber = account?.phone ?? "";
            storedAge = Mathf.Clamp(account?.age ?? defaults.demoAge, 3, 17);
            storedAvatar = Mathf.Clamp(account?.avatar ?? (int)defaults.demoAvatar, 0, AvatarNames.Length - 1);
            wornOutfit = Mathf.Clamp(account?.outfit ?? (int)defaults.startingShirt, 0, outfitSprites.Length - 1);
            ownedOutfits = account?.owned ?? defaults.OwnedMask;
            coins = account?.balance ?? defaults.startingCoins;
            chapterStickerMask = account?.chapterStickerMask & 15 ?? 0;
            if (account != null && account.stickers > 0)
            {
                // The driving game in chapter 2 was the first reward in count-only saves.
                int count = Mathf.Clamp(account.stickers, 1, 4);
                chapterStickerMask |= count == 1 ? 2 : (1 << count) - 1;
                account.chapterStickerMask = chapterStickerMask;
                account.stickers = 0;
            }
            inboxRead = account?.read ?? (int)defaults.readMail;
            selectedAge = account?.age ?? defaults.startingAge;
            chosenAvatar = storedAvatar;
            chosenOutfit = wornOutfit;
            unreadOnly = editingAvatar = false;
        }

        private bool HasLegacyProfile(string phone) => !accounts.legacyImported && PlayerPrefs.HasKey(Prefs + "Name")
            && NormalizePhone(PlayerPrefs.GetString(Prefs + "Phone", "")) == phone;

        private void ImportLegacyProgress(LocalAccount account)
        {
            account.outfit = PlayerPrefs.GetInt(Prefs + "Outfit", account.outfit);
            account.owned = PlayerPrefs.GetInt(Prefs + "OwnedOutfits", account.owned);
            account.balance = PlayerPrefs.GetInt(Prefs + "Coins", account.balance);
            account.stickers = PlayerPrefs.GetInt(Prefs + "Stickers", account.stickers);
            account.read = PlayerPrefs.GetInt(Prefs + "InboxRead", account.read);
            account.quizComplete = PlayerPrefs.GetInt(Prefs + "QuizComplete") == 1;
            accounts.legacyImported = true;
        }

        private void WriteAccounts()
        {
            PlayerPrefs.SetString(accountStoreKey, JsonUtility.ToJson(accounts));
            PlayerPrefs.Save();
        }

        private void SaveAccount()
        {
            if (activeAccount == null)
                return;
            activeAccount.name = displayName;
            activeAccount.age = storedAge;
            activeAccount.avatar = storedAvatar;
            activeAccount.outfit = wornOutfit;
            activeAccount.owned = ownedOutfits;
            activeAccount.balance = coins;
            activeAccount.chapterStickerMask = chapterStickerMask;
            activeAccount.read = inboxRead;
            WriteAccounts();
        }

        private void CompleteSignIn(LocalAccount account)
        {
            LoadAccount(account);
            accounts.session = account.phone;
            PlayerPrefs.SetInt(Prefs + "Onboarded", 1);
            WriteAccounts();
            Open(ScreenId.Home, true);
        }

        private void SignOut()
        {
            CloseNotice();
            accounts.session = "";
            WriteAccounts();
            LoadAccount(null);
            registerPhone.SetTextWithoutNotify("");
            loginPhone.SetTextWithoutNotify("");
            Open(ScreenId.Welcome, true);
        }

        private async void SubmitAuth(bool registration)
        {
            if (authBusy) return;
            ClearAuthError();
            var phone = registration ? registerPhone : loginPhone;
            var password = registration ? registerPassword : loginPassword;
            if (ShowAuthErrorIfInvalid(phone) || ShowAuthErrorIfInvalid(password)
                || (registration && ShowAuthErrorIfInvalid(confirmation)))
                return;
            string number = NormalizePhone(phone.text);
            LocalAccount account = accounts.Find(number);
            if (registration && account != null)
            {
                ShowAuthErrorIfInvalid(phone, "Số điện thoại này đã đăng ký.");
                return;
            }
            if (!registration && account == null && HasLegacyProfile(number))
            {
                ShowAuthErrorIfInvalid(phone, "Hồ sơ cũ: hãy đăng ký số này để đặt mật khẩu.");
                return;
            }
            string secret = password.text;
            string salt = account?.salt ?? NewSalt();
            var button = registration ? registerSubmit : loginSubmit;
            var label = button.transform.parent.Find("Nhãn").GetComponent<Text>();
            string title = label.text;
            int generation = authGeneration;
            authBusy = true;
            button.interactable = false;
            label.text = "Đang xử lý…";
            try
            {
                byte[] hash = await DerivePassword(secret, salt);
                if (!this || generation != authGeneration || NormalizePhone(phone.text) != number ||
                    password.text != secret || (registration && confirmation.text != secret)) return;
                if (!registration)
                {
                    if (account == null || !Matches(hash, account))
                        ShowAuthErrorIfInvalid(password, "Số điện thoại hoặc mật khẩu chưa đúng.");
                    else
                        CompleteSignIn(account);
                    return;
                }
                registrationDraft = NewAccount(number, salt, Convert.ToBase64String(hash));
                bool legacy = HasLegacyProfile(number);
                selectedAge = legacy ? Mathf.Clamp(PlayerPrefs.GetInt(Prefs + "Age", registrationDraft.age), 3, 17) : registrationDraft.age;
                chosenAvatar = legacy ? Mathf.Clamp(PlayerPrefs.GetInt(Prefs + "Avatar", registrationDraft.avatar), 0, AvatarNames.Length - 1) : registrationDraft.avatar;
                setupName.SetTextWithoutNotify(legacy ? PlayerPrefs.GetString(Prefs + "Name") : "");
                Open(ScreenId.Name);
            }
            catch (Exception ex)
            {
                if (this && generation == authGeneration)
                    ShowAuthErrorIfInvalid(password, "Chưa thể xử lý. Hãy thử lại.");
                Debug.LogException(ex);
            }
            finally
            {
                if (this && button && generation == authGeneration)
                {
                    button.interactable = true;
                    label.text = title;
                }
                if (generation == authGeneration) authBusy = false;
            }
        }

        private void ChangePassword()
        {
            if (activeAccount == null)
            {
                SimpleNotice("Mật khẩu", "Hãy đăng nhập để đổi mật khẩu.");
                return;
            }
            var card = NoticeCard("Đổi mật khẩu", 350);
            InputField PasswordField(string title, float y) => FieldOn(card, title, new Rect(24, y, 280, 48),
                title, 16, InputField.ContentType.Password, 64);
            var old = PasswordField("Mật khẩu hiện tại", 68);
            var next = PasswordField("Mật khẩu mới", 125);
            var repeat = PasswordField("Nhập lại mật khẩu mới", 182);
            var feedback = Label(card, "Phản hồi", new Rect(24, 230, 280, 48), "", 14, Warning);
            var owner = activeAccount;
            bool busy = false;
            ModalButton(card, "Hủy", new Rect(24, 278, 128, 48), CloseNotice, outline: true);
            ModalButton(card, "Lưu", new Rect(176, 278, 128, 48), async () =>
            {
                if (busy) return;
                if (next.text.Length < 6 || next.text != repeat.text)
                {
                    feedback.text = next.text.Length < 6 ? "Mật khẩu cần ít nhất 6 ký tự." : "Hai mật khẩu mới chưa trùng khớp.";
                    return;
                }
                busy = true;
                old.interactable = next.interactable = repeat.interactable = false;
                feedback.text = "Đang lưu…";
                string newPassword = next.text;
                try
                {
                    byte[] hash = await DerivePassword(old.text, owner.salt);
                    if (!card || !card.gameObject.activeInHierarchy || owner != activeAccount) return;
                    if (!Matches(hash, owner))
                    {
                        feedback.text = "Mật khẩu hiện tại chưa đúng.";
                        return;
                    }
                    string salt = NewSalt();
                    byte[] updated = await DerivePassword(newPassword, salt);
                    if (!card || !card.gameObject.activeInHierarchy || owner != activeAccount) return;
                    owner.salt = salt;
                    owner.verifier = Convert.ToBase64String(updated);
                    WriteAccounts();
                    SimpleNotice("Mật khẩu", "Đã lưu mật khẩu mới.");
                }
                catch (Exception ex)
                {
                    if (feedback) feedback.text = "Chưa thể lưu. Hãy thử lại.";
                    Debug.LogException(ex);
                }
                finally
                {
                    busy = false;
                    if (old) old.interactable = next.interactable = repeat.interactable = true;
                }
            });
        }
    }
}
