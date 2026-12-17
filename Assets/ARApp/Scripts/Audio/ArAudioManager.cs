using UnityEngine;

namespace RungChuongVang
{
    /// <summary>
    /// Bộ điều phối âm thanh tập trung: tách kênh Nhạc nền (BGM), Âm thanh AR,
    /// Hiệu ứng UI và Giọng đọc (Voice-Over với cơ chế tự giảm nhạc nền - ducking).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ArAudioManager : MonoBehaviour
    {
        public enum BgmTrack
        {
            None,
            MenuCalm,
            ScanAmbient,
            C1Workshop,
            C2Forest,
            Quiz
        }

        private const string PrefPrefix = "RungChuongVang.Settings.";

        public static ArAudioManager Instance { get; private set; }

        private ArAudioBank bank;
        private AudioSource musicPrimary;
        private AudioSource musicSecondary;
        private AudioSource uiSfxSource;
        private AudioSource arSfxSource;
        private AudioSource uiDetailSource;
        private AudioSource arPopSource;
        private AudioSource arChimeSource;
        private float uiDetailGain;
        private float chimeDuration;
        private float chimeGain;
        private AudioSource voiceSource;

        private BgmTrack currentTrack = BgmTrack.None;
        private bool primaryActive = true;
        private float crossfadeDuration = 0.6f;
        private float crossfadeProgress = 1f;

        private float musicVolume = 0.7f;
        private float arVolume = 0.6f;
        private float effectsVolume = 0.5f;
        private bool touchFeedbackEnabled = true;

        private float currentDuck = 1f;

        private float lastSnapZoneTime = -10f;
        private float lastVoiceEndTime = -10f;
        private int lastUiSoundFrame = -1;

        public static ArAudioManager Ensure(AppDefaults defaults = null)
        {
            if (Instance == null)
            {
                Instance = FindAnyObjectByType<ArAudioManager>();
                if (Instance == null)
                {
                    var go = new GameObject("ArAudioManager");
                    DontDestroyOnLoad(go);
                    Instance = go.AddComponent<ArAudioManager>();
                }
            }

            if (defaults != null)
                Instance.Initialize(defaults);
            else if (Instance.bank == null)
                Instance.TryLoadDefaultBank();

            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            if (transform.parent == null)
                DontDestroyOnLoad(gameObject);

            BuildSources();
            RestoreGlobalListener();
            LoadStoredSettings(0.7f, 0.6f, 0.5f, true);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void Initialize(AppDefaults defaults, ArAudioBank explicitBank = null)
        {
            BuildSources();
            RestoreGlobalListener();

            if (explicitBank != null)
                bank = explicitBank;
            else if (defaults != null && defaults.audioBank != null)
                bank = defaults.audioBank;
            else
                TryLoadDefaultBank();

            // Decode the first UI sounds before their corresponding animations start.
            if (bank != null && bank.sfxButtonTap != null && bank.sfxButtonTap.loadState == AudioDataLoadState.Unloaded)
                bank.sfxButtonTap.LoadAudioData();
            if (bank != null && bank.sfxIntroSparkle != null && bank.sfxIntroSparkle.loadState == AudioDataLoadState.Unloaded)
                bank.sfxIntroSparkle.LoadAudioData();

            float defMusic = defaults != null ? defaults.music : 0.7f;
            float defAr = defaults != null ? defaults.arVolume : 0.6f;
            float defFx = defaults != null ? defaults.effects : 0.5f;
            bool defTouch = defaults == null || defaults.touchFeedback;
            LoadStoredSettings(defMusic, defAr, defFx, defTouch);
            ApplyVolumesImmediate();
        }

        private void TryLoadDefaultBank()
        {
            if (bank != null)
                return;
            bank = Resources.Load<ArAudioBank>("ArAudioBank");
#if UNITY_EDITOR
            if (bank == null)
                bank = UnityEditor.AssetDatabase.LoadAssetAtPath<ArAudioBank>("Assets/ARApp/Audio/ArAudioBank.asset");
#endif
        }

        private static void RestoreGlobalListener()
        {
            // Keep master AudioListener unmuted so Music / AR / SFX channels remain independent.
            AudioListener.volume = 1f;
        }

        private void BuildSources()
        {
            if (musicPrimary != null)
                return;

            musicPrimary = CreateSource("BGM_A", loop: true, priority: 64);
            musicSecondary = CreateSource("BGM_B", loop: true, priority: 65);
            uiSfxSource = CreateSource("SFX_UI", loop: false, priority: 120);
            arSfxSource = CreateSource("SFX_AR", loop: false, priority: 110);
            uiDetailSource = CreateSource("SFX_UI_Detail", loop: false, priority: 120);
            arPopSource = CreateSource("SFX_AR_Pop", loop: false, priority: 115);
            arChimeSource = CreateSource("SFX_AR_Chime", loop: false, priority: 115);
            voiceSource = CreateSource("Voice_Narrator", loop: false, priority: 32);
        }

        private AudioSource CreateSource(string childName, bool loop, int priority)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            src.priority = priority;
            return src;
        }

        private void LoadStoredSettings(float defMusic, float defAr, float defFx, bool defTouch)
        {
            musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefPrefix + "Nhạc nền", defMusic));
            arVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefPrefix + "Âm thanh AR", defAr));
            effectsVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefPrefix + "Hiệu ứng âm thanh", defFx));
            touchFeedbackEnabled = PlayerPrefs.GetInt(PrefPrefix + "Phản hồi chạm", defTouch ? 1 : 0) == 1;
        }

        public void SetMusicVolume(float value)
        {
            RestoreGlobalListener();
            musicVolume = Mathf.Clamp01(value);
            ApplyMusicMix();
        }

        public void SetArVolume(float value)
        {
            arVolume = Mathf.Clamp01(value);
            arSfxSource.volume = arVolume;
            arPopSource.volume = arVolume;
            UpdateChime();
        }

        public void SetEffectsVolume(float value)
        {
            effectsVolume = Mathf.Clamp01(value);
            uiSfxSource.volume = effectsVolume;
            uiDetailSource.volume = effectsVolume * uiDetailGain;
        }

        public void SetTouchFeedback(bool enabled)
        {
            touchFeedbackEnabled = enabled;
        }

        public BgmTrack CurrentTrack => currentTrack;

        public void PlayBgm(BgmTrack track, float fadeSeconds = 0.6f)
        {
            if (bank == null)
                TryLoadDefaultBank();
            if (track == currentTrack)
                return;

            currentTrack = track;
            if (track == BgmTrack.None || bank == null)
            {
                FadeOutMusic(fadeSeconds);
                return;
            }

            AudioClip mainClip = null;
            switch (track)
            {
                case BgmTrack.MenuCalm:
                    mainClip = bank.bgmMenuCalm;
                    break;
                case BgmTrack.ScanAmbient:
                    mainClip = bank.bgmScanAmbient;
                    break;
                case BgmTrack.C1Workshop:
                    mainClip = bank.bgmC1Workshop;
                    break;
                case BgmTrack.C2Forest:
                    mainClip = bank.bgmC2Sunny;
                    break;
                case BgmTrack.Quiz:
                    mainClip = bank.bgmQuiz != null ? bank.bgmQuiz : bank.bgmMenuCalm;
                    break;
            }

            if (mainClip == null)
            {
                FadeOutMusic(fadeSeconds);
                return;
            }

            AudioSource incoming = primaryActive ? musicSecondary : musicPrimary;
            primaryActive = !primaryActive;
            crossfadeDuration = Mathf.Max(0.05f, fadeSeconds);
            crossfadeProgress = 0f;

            incoming.clip = mainClip;
            incoming.time = 0f;
            incoming.volume = 0f;
            incoming.Play();
        }

        private void FadeOutMusic(float fadeSeconds)
        {
            AudioSource incoming = primaryActive ? musicSecondary : musicPrimary;
            primaryActive = !primaryActive;
            crossfadeDuration = Mathf.Max(0.05f, fadeSeconds);
            crossfadeProgress = 0f;
            incoming.Stop();
            incoming.clip = null;
            incoming.volume = 0f;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            // Voice-over smooth BGM ducking
            bool voicePlaying = voiceSource != null && voiceSource.isPlaying;
            float targetDuck = voicePlaying ? 0.28f : 1f;
            currentDuck = Mathf.MoveTowards(currentDuck, targetDuck, dt * (voicePlaying ? 5f : 2.2f));

            // Crossfade progress
            if (crossfadeProgress < 1f)
                crossfadeProgress = Mathf.Min(1f, crossfadeProgress + dt / crossfadeDuration);

            ApplyMusicMix();

            UpdateChime();
        }

        private void ApplyVolumesImmediate()
        {
            ApplyMusicMix();
            SetEffectsVolume(effectsVolume);
            SetArVolume(arVolume);
        }

        private void ApplyMusicMix()
        {
            if (musicPrimary == null || musicSecondary == null)
                return;

            float baseBgm = musicVolume * 0.42f * currentDuck;
            AudioSource active = primaryActive ? musicPrimary : musicSecondary;
            AudioSource outgoing = primaryActive ? musicSecondary : musicPrimary;

            float fadeOut = 1f - crossfadeProgress;
            outgoing.volume = baseBgm * fadeOut;
            if (crossfadeProgress >= 1f && outgoing.isPlaying)
                outgoing.Stop();

            active.volume = baseBgm * crossfadeProgress;
        }

        // ---- UI SFX ----

        public void PlayButtonTap(bool changingTouchFeedback = false)
        {
            // A result cue (error, reward, outfit, quiz) already acknowledges this click.
            if ((!touchFeedbackEnabled && !changingTouchFeedback) || lastUiSoundFrame == Time.frameCount || bank == null)
                return;
            PlayUiOneShot(bank.sfxButtonTap, 0.8f);
        }

        public void PlayIntroSparkle()
        {
            if (bank != null)
                PlayUiOneShot(bank.sfxIntroSparkle, 0.8f);
        }

        public void PlayErrorShake()
        {
            if (bank != null)
                PlayUiOneShot(bank.sfxErrorShake, 0.9f);
        }

        public void PlayWardrobeEquip()
        {
            if (bank != null)
                PlayUiDetail(bank.sfxWardrobeEquip, 0.7f, 1.05f);
        }

        public void PlayPageTurn()
        {
            // Start just before the paper sweep. The full clip includes a lead-in for Milo.
            if (bank != null)
                PlayUiDetail(bank.sfxC1PaperWhoosh, 0.72f, 1.45f, 0.58f);
        }

        public void PlayStickerReward(bool earned)
        {
            if (bank == null)
                return;
            if (earned)
                PlayUiDetail(bank.sfxStickerUnlock, 0.85f, 1.15f);
            else
                PlayUiDetail(bank.sfxStickerRepeat, 0.85f, 1f);
        }

        public void PlayGrandPrizeBell()
        {
            if (bank != null)
                PlayUiOneShot(bank.sfxGrandPrizeBell, 1f);
        }

        public void PlayQuizResult(bool correct)
        {
            if (bank == null)
                return;
            if (correct)
                PlayUiOneShot(bank.sfxQuizCorrect ?? bank.sfxGrandPrizeBell, 0.95f);
            else
                PlayUiDetail(bank.sfxQuizWrong, 0.85f, 0.9f);
            AudioClip voice = correct ? bank.voiceQuizCorrect : bank.voiceQuizRetry;
            if (voice != null)
                PlayVoice(voice, isArContext: false);
        }

        // ---- AR & CHAPTER SFX ----

        public void PlayScanFound()
        {
            if (bank != null)
                PlayArOneShot(bank.sfxScanFound, 0.95f);
        }

        public void PlayC1MiloTap()
        {
            if (bank != null)
                PlayArPop(bank.sfxC1MiloTap, 1f, 1f);
        }

        public void PlayC1PaperWhoosh()
        {
            if (bank != null)
                PlayArOneShot(bank.sfxC1PaperWhoosh, 0.85f);
        }

        public void PlayC1BoxPop()
        {
            if (bank != null)
                PlayArPop(bank.sfxC1BoxPop, 0.9f, 0.85f);
        }

        public void PlayC1PieceGrab()
        {
            if (bank != null)
                PlayArPop(bank.sfxC1PieceGrab, 0.5f, 1.15f);
        }

        public void PlayC1SnapZone()
        {
            if (bank == null || bank.sfxC1SnapZone == null || Time.unscaledTime - lastSnapZoneTime < 0.35f)
                return;
            lastSnapZoneTime = Time.unscaledTime;
            PlayArPop(bank.sfxC1SnapZone, 0.32f, 1.35f);
        }

        public void PlayC1PieceSnap(int placedCount = 1, int totalCount = 7)
        {
            if (bank == null)
                return;
            float progress = totalCount > 1 ? Mathf.Clamp01((placedCount - 1f) / (totalCount - 1f)) : 0f;
            PlayArPop(bank.sfxC1PieceSnap, 0.9f, Mathf.Lerp(1f, 1.03f, progress));
        }

        public void PlayC1PieceDetach()
        {
            if (bank != null)
                PlayArPop(bank.sfxC1PieceDetach, 0.58f, 0.78f);
        }

        public void PlayC1Complete()
        {
            if (bank == null)
                return;
            // Completion fires on the last drop. Give its wooden click room before the fanfare.
            if (bank.sfxC1Complete != null && arVolume > 0.001f)
            {
                arSfxSource.clip = bank.sfxC1Complete;
                arSfxSource.PlayDelayed(bank.sfxC1PieceSnap != null ? 0.2f : 0f);
            }
            if (bank.voiceC1Complete != null)
                PlayVoice(bank.voiceC1Complete, isArContext: true);
        }

        public void PlayC2LetterCollect(float progress01 = 0f)
        {
            if (bank == null)
                return;
            float pitch = Mathf.Lerp(1.1f, 1.3f, Mathf.Clamp01(progress01));
            PlayArPop(bank.sfxC2LetterCollect, 0.75f, pitch);
        }

        public enum ObstacleSurface { Rock, Wood, Bush }

        public void PlayC2ObstacleHit(ObstacleSurface surface)
        {
            if (bank == null) return;
            AudioClip clip = surface switch
            {
                ObstacleSurface.Wood => bank.sfxC2ObstacleWood,
                ObstacleSurface.Bush => bank.sfxC2ObstacleBush,
                _ => bank.sfxC2ObstacleHit
            };
            PlayArOneShot(clip ? clip : bank.sfxC2ObstacleHit, 0.78f);
        }

        public void PlayC2Milestone()
        {
            if (bank == null)
                return;
            PlayChime(bank.sfxC2Milestone, 0.9f, 1.12f, 0.68f);
            if (bank.voiceC2Milestone != null)
                PlayVoice(bank.voiceC2Milestone, isArContext: true);
        }

        public void PlayC2WinBell()
        {
            if (bank == null)
                return;
            arChimeSource.Stop();
            PlayArOneShot(bank.sfxC2WinBell, 1f);
            if (bank.voiceC2Complete != null)
                PlayVoice(bank.voiceC2Complete, isArContext: true);
        }

        // ---- VOICE OVER (with optional future clips) ----

        public void PlayVoiceCue(AudioClip clip, bool isArContext = true, float minCooldown = 1.5f)
        {
            if (clip == null || voiceSource == null)
                return;
            if (Time.unscaledTime - lastVoiceEndTime < minCooldown && !voiceSource.isPlaying)
                return;
            PlayVoice(clip, isArContext);
        }

        public void PlayVoice(AudioClip clip, bool isArContext = true)
        {
            if (clip == null || voiceSource == null)
                return;
            float channelVol = isArContext ? arVolume : effectsVolume;
            if (channelVol <= 0.001f)
                return;
            voiceSource.Stop();
            voiceSource.clip = clip;
            voiceSource.volume = Mathf.Clamp01(channelVol * 1.1f);
            voiceSource.pitch = 1f;
            voiceSource.Play();
            lastVoiceEndTime = Time.unscaledTime + clip.length;
        }

        public void StopVoice()
        {
            if (voiceSource != null && voiceSource.isPlaying)
                voiceSource.Stop();
        }

        public ArAudioBank Bank => bank;

        private void PlayUiOneShot(AudioClip clip, float scale)
        {
            if (clip == null || uiSfxSource == null || effectsVolume <= 0.001f)
                return;
            lastUiSoundFrame = Time.frameCount;
            uiSfxSource.PlayOneShot(clip, scale);
        }

        // Pitch belongs to the source. Keep UI clicks and long AR clips at their original pitch.
        private void PlayUiDetail(AudioClip clip, float gain, float pitch, float start = 0f)
        {
            if (clip == null || effectsVolume <= 0.001f)
                return;
            lastUiSoundFrame = Time.frameCount;
            uiDetailGain = gain;
            uiDetailSource.Stop();
            uiDetailSource.clip = clip;
            uiDetailSource.volume = effectsVolume * gain;
            uiDetailSource.pitch = pitch;
            uiDetailSource.time = start < clip.length ? start : 0f;
            uiDetailSource.Play();
        }

        private void PlayArPop(AudioClip clip, float gain, float pitch)
        {
            if (clip == null || arVolume <= 0.001f)
                return;
            arPopSource.pitch = pitch;
            arPopSource.PlayOneShot(clip, gain);
        }

        private void PlayChime(AudioClip clip, float gain, float pitch, float duration)
        {
            if (clip == null || arVolume <= 0.001f)
                return;
            arChimeSource.Stop();
            arChimeSource.clip = clip;
            arChimeSource.pitch = pitch;
            arChimeSource.volume = arVolume * gain;
            chimeGain = gain;
            chimeDuration = duration;
            arChimeSource.Play();
        }

        private void UpdateChime()
        {
            if (!arChimeSource.isPlaying)
                return;
            float remaining = chimeDuration - arChimeSource.time / arChimeSource.pitch;
            if (remaining <= 0f)
                arChimeSource.Stop();
            else
                arChimeSource.volume = arVolume * chimeGain * Mathf.Clamp01(remaining / 0.13f);
        }

        private void PlayArOneShot(AudioClip clip, float scale)
        {
            if (clip == null || arSfxSource == null || arVolume <= 0.001f)
                return;
            arSfxSource.PlayOneShot(clip, scale);
        }
    }
}
