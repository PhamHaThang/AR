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
        private AudioSource musicLayerB;
        private AudioSource uiSfxSource;
        private AudioSource arSfxSource;
        private AudioSource arEngineSource;
        private AudioSource voiceSource;

        private BgmTrack currentTrack = BgmTrack.None;
        private bool primaryActive = true;
        private float crossfadeDuration = 0.6f;
        private float crossfadeProgress = 1f;

        private float musicVolume = 0.7f;
        private float arVolume = 0.6f;
        private float effectsVolume = 0.5f;
        private bool touchFeedbackEnabled = true;

        private float c2SunnyTarget;
        private float c2SunnyCurrent;
        private float currentDuck = 1f;

        private bool arEngineDesired;
        private float arEngineTargetVolume;
        private float arEngineTargetPitch = 1f;

        private float lastSnapZoneTime = -10f;
        private float lastVoiceEndTime = -10f;
        private int suppressGenericTapFrame = -1;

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
            musicLayerB = CreateSource("BGM_LayerB", loop: true, priority: 66);
            uiSfxSource = CreateSource("SFX_UI", loop: false, priority: 120);
            arSfxSource = CreateSource("SFX_AR", loop: false, priority: 110);
            arEngineSource = CreateSource("AR_EngineLoop", loop: true, priority: 100);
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
        }

        public void SetEffectsVolume(float value)
        {
            effectsVolume = Mathf.Clamp01(value);
            uiSfxSource.volume = effectsVolume;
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
            AudioClip layerClip = null;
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
                    mainClip = bank.bgmC2Mysterious != null ? bank.bgmC2Mysterious : bank.bgmC2Sunny;
                    layerClip = bank.bgmC2Sunny;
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

            if (track == BgmTrack.C2Forest && layerClip != null && layerClip != mainClip)
            {
                c2SunnyCurrent = c2SunnyTarget;
                musicLayerB.clip = layerClip;
                musicLayerB.time = 0f;
                musicLayerB.volume = 0f;
                musicLayerB.Play();
            }
            else if (musicLayerB.isPlaying)
            {
                musicLayerB.Stop();
                musicLayerB.clip = null;
            }
        }

        public void SetChapterTwoForestBlend(float sunny01)
        {
            c2SunnyTarget = Mathf.Clamp01(sunny01);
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
            if (musicLayerB.isPlaying)
                musicLayerB.Stop();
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

            if (currentTrack == BgmTrack.C2Forest)
                c2SunnyCurrent = Mathf.MoveTowards(c2SunnyCurrent, c2SunnyTarget, dt * 1.1f);

            ApplyMusicMix();

            // Smooth engine loop volume & pitch
            if (arEngineSource != null)
            {
                float targetVol = arEngineDesired ? arEngineTargetVolume * arVolume : 0f;
                arEngineSource.volume = Mathf.MoveTowards(arEngineSource.volume, targetVol, dt * 3.5f);
                arEngineSource.pitch = Mathf.Lerp(arEngineSource.pitch, arEngineTargetPitch, dt * 6f);
                if (!arEngineDesired && arEngineSource.volume <= 0.002f && arEngineSource.isPlaying)
                    arEngineSource.Stop();
            }
        }

        private void ApplyVolumesImmediate()
        {
            ApplyMusicMix();
            if (uiSfxSource != null) uiSfxSource.volume = effectsVolume;
            if (arSfxSource != null) arSfxSource.volume = arVolume;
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

            if (currentTrack == BgmTrack.C2Forest && musicLayerB != null && musicLayerB.clip != null && active.isPlaying)
            {
                active.volume = baseBgm * crossfadeProgress * (1f - c2SunnyCurrent);
                musicLayerB.volume = baseBgm * crossfadeProgress * c2SunnyCurrent;
                if (!musicLayerB.isPlaying)
                {
                    musicLayerB.time = Mathf.Repeat(active.time, musicLayerB.clip.length);
                    musicLayerB.Play();
                }
            }
            else
            {
                active.volume = baseBgm * crossfadeProgress;
            }
        }

        // ---- UI SFX ----

        public void SuppressNextButtonTap()
        {
            suppressGenericTapFrame = Time.frameCount;
        }

        public void PlayButtonTap()
        {
            if (!touchFeedbackEnabled || suppressGenericTapFrame == Time.frameCount || bank == null)
                return;
            PlayUiOneShot(bank.sfxButtonTap, 0.8f, 0.96f, 1.05f);
        }

        public void PlayBack()
        {
            SuppressNextButtonTap();
            if (bank != null)
                PlayUiOneShot(bank.sfxBack, 0.85f, 0.98f, 1.02f);
        }

        public void PlayTabSwitch()
        {
            SuppressNextButtonTap();
            if (bank != null)
                PlayUiOneShot(bank.sfxTabSwitch, 0.85f, 0.98f, 1.04f);
        }

        public void PlayIntroSparkle()
        {
            if (bank != null)
                PlayUiOneShot(bank.sfxIntroSparkle, 0.8f, 1f, 1f);
        }

        public void PlayErrorShake()
        {
            SuppressNextButtonTap();
            if (bank != null)
                PlayUiOneShot(bank.sfxErrorShake, 0.9f, 0.98f, 1.02f);
        }

        public void PlayWardrobeEquip()
        {
            SuppressNextButtonTap();
            if (bank != null)
                PlayUiOneShot(bank.sfxWardrobeEquip, 0.95f, 0.98f, 1.04f);
        }

        public void PlayStickerUnlock()
        {
            if (bank != null)
                PlayUiOneShot(bank.sfxStickerUnlock, 0.95f, 1f, 1f);
        }

        public void PlayGrandPrizeBell()
        {
            SuppressNextButtonTap();
            if (bank != null)
                PlayUiOneShot(bank.sfxGrandPrizeBell, 1f, 1f, 1f);
        }

        public void PlayQuizResult(bool correct)
        {
            SuppressNextButtonTap();
            if (bank == null)
                return;
            PlayUiOneShot(correct ? bank.sfxQuizCorrect : bank.sfxQuizWrong, 0.95f, 1f, 1f);
            AudioClip voice = correct ? bank.voiceQuizCorrect : bank.voiceQuizRetry;
            if (voice != null)
                PlayVoice(voice, isArContext: false);
        }

        // ---- AR & CHAPTER SFX ----

        public void PlayScanFound()
        {
            if (bank != null)
                PlayArOneShot(bank.sfxScanFound, 0.95f, 1f, 1f);
        }

        public void PlayC1MiloTap()
        {
            if (bank != null)
                PlayArOneShot(bank.sfxC1MiloTap, 0.9f, 0.96f, 1.06f);
        }

        public void PlayC1PaperWhoosh()
        {
            if (bank != null)
                PlayArOneShot(bank.sfxC1PaperWhoosh, 0.85f, 0.97f, 1.03f);
        }

        public void PlayC1BoxPop()
        {
            if (bank != null)
                PlayArOneShot(bank.sfxC1BoxPop, 0.92f, 0.97f, 1.05f);
        }

        public void PlayC1PieceGrab()
        {
            if (bank != null)
                PlayArOneShot(bank.sfxC1PieceGrab, 0.85f, 0.95f, 1.06f);
        }

        public void PlayC1SnapZone()
        {
            if (bank == null || Time.unscaledTime - lastSnapZoneTime < 0.35f)
                return;
            lastSnapZoneTime = Time.unscaledTime;
            PlayArOneShot(bank.sfxC1SnapZone, 0.65f, 0.98f, 1.04f);
        }

        public void PlayC1PieceSnap(int placedCount = 1, int totalCount = 7)
        {
            if (bank == null)
                return;
            float progress = totalCount > 1 ? Mathf.Clamp01((placedCount - 1f) / (totalCount - 1f)) : 0f;
            float pitch = Mathf.Lerp(0.96f, 1.18f, progress);
            PlayArOneShot(bank.sfxC1PieceSnap, 0.95f, pitch, pitch);
        }

        public void PlayC1PieceDetach()
        {
            if (bank != null)
                PlayArOneShot(bank.sfxC1PieceDetach, 0.8f, 0.96f, 1.02f);
        }

        public void PlayC1Complete()
        {
            if (bank == null)
                return;
            PlayArOneShot(bank.sfxC1Complete, 1f, 1f, 1f);
            if (bank.voiceC1Complete != null)
                PlayVoice(bank.voiceC1Complete, isArContext: true);
        }

        public void SetArEngineLoop(bool active, float normalizedSpeed01 = 0f, bool pausedOrStunned = false)
        {
            if (bank == null)
                TryLoadDefaultBank();

            if (!active || pausedOrStunned || bank == null || bank.sfxC2EngineLoop == null)
            {
                arEngineDesired = false;
                return;
            }

            arEngineDesired = true;
            float speed = Mathf.Clamp01(normalizedSpeed01);
            arEngineTargetVolume = Mathf.Lerp(0.22f, 0.42f, speed);
            arEngineTargetPitch = Mathf.Lerp(0.88f, 1.28f, speed);

            if (arEngineSource != null)
            {
                if (arEngineSource.clip != bank.sfxC2EngineLoop)
                    arEngineSource.clip = bank.sfxC2EngineLoop;
                if (!arEngineSource.isPlaying && arVolume > 0.001f)
                    arEngineSource.Play();
            }
        }

        public void StopArLoops()
        {
            arEngineDesired = false;
            if (arEngineSource != null && arEngineSource.isPlaying)
                arEngineSource.Stop();
        }

        public void PlayC2LetterCollect(float progress01 = 0f)
        {
            if (bank == null)
                return;
            float pitch = Mathf.Lerp(0.95f, 1.24f, Mathf.Clamp01(progress01));
            PlayArOneShot(bank.sfxC2LetterCollect, 0.95f, pitch, pitch);
        }

        public void PlayC2ObstacleHit()
        {
            if (bank != null)
                PlayArOneShot(bank.sfxC2ObstacleHit, 0.95f, 0.94f, 1.02f);
        }

        public void PlayC2Milestone()
        {
            if (bank == null)
                return;
            PlayArOneShot(bank.sfxC2Milestone, 0.95f, 1f, 1f);
            if (bank.voiceC2Milestone != null)
                PlayVoice(bank.voiceC2Milestone, isArContext: true);
        }

        public void PlayC2WinBell()
        {
            StopArLoops();
            if (bank == null)
                return;
            PlayArOneShot(bank.sfxC2WinBell, 1f, 1f, 1f);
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

        private void PlayUiOneShot(AudioClip clip, float scale, float pitchMin, float pitchMax)
        {
            if (clip == null || uiSfxSource == null || effectsVolume <= 0.001f)
                return;
            uiSfxSource.pitch = Random.Range(pitchMin, pitchMax);
            uiSfxSource.PlayOneShot(clip, effectsVolume * scale);
        }

        private void PlayArOneShot(AudioClip clip, float scale, float pitchMin, float pitchMax)
        {
            if (clip == null || arSfxSource == null || arVolume <= 0.001f)
                return;
            arSfxSource.pitch = Random.Range(pitchMin, pitchMax);
            arSfxSource.PlayOneShot(clip, arVolume * scale);
        }
    }
}
