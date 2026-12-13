using System.IO;
using RungChuongVang;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class ArAudioBankBuilder
{
    private const string AudioRoot = "Assets/ARApp/Audio";
    private const string BgmFolder = AudioRoot + "/BGM";
    private const string SfxFolder = AudioRoot + "/SFX";
    private const string BankPath = AudioRoot + "/ArAudioBank.asset";

    static ArAudioBankBuilder()
    {
        EditorApplication.delayCall += EnsureSetupIfNeeded;
    }

    private static void EnsureSetupIfNeeded()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            return;

        var bank = AssetDatabase.LoadAssetAtPath<ArAudioBank>(BankPath);
        var defaults = AppDefaultsInspector.ProjectDefaults;
        if (bank == null || (defaults != null && defaults.audioBank == null))
            SetupAudioBank();
    }

    [MenuItem("Tools/Rung Chuông Vàng/Setup Audio Bank")]
    public static void SetupAudioBank()
    {
        if (!AssetDatabase.IsValidFolder(AudioRoot))
            return;

        ConfigureAudioImporters(BgmFolder, isBgm: true);
        ConfigureAudioImporters(SfxFolder, isBgm: false);

        var bank = AssetDatabase.LoadAssetAtPath<ArAudioBank>(BankPath);
        if (bank == null)
        {
            bank = ScriptableObject.CreateInstance<ArAudioBank>();
            AssetDatabase.CreateAsset(bank, BankPath);
        }

        // BGM
        bank.bgmMenuCalm = LoadClip(BgmFolder, "bgm_menu_calm");
        bank.bgmScanAmbient = LoadClip(BgmFolder, "bgm_scan_ambient");
        bank.bgmC1Workshop = LoadClip(BgmFolder, "bgm_c1_workshop");
        bank.bgmC2Mysterious = LoadClip(BgmFolder, "bgm_c2_mysterious");
        bank.bgmC2Sunny = LoadClip(BgmFolder, "bgm_c2_sunny");
        bank.bgmQuiz = LoadClip(BgmFolder, "bgm_quiz");

        // UI SFX
        bank.sfxButtonTap = LoadClip(SfxFolder, "sfx_btn_tap");
        bank.sfxBack = LoadClip(SfxFolder, "sfx_back");
        bank.sfxTabSwitch = LoadClip(SfxFolder, "sfx_tab_switch");
        bank.sfxIntroSparkle = LoadClip(SfxFolder, "sfx_intro_sparkle");
        bank.sfxErrorShake = LoadClip(SfxFolder, "sfx_error_shake");
        bank.sfxWardrobeEquip = LoadClip(SfxFolder, "sfx_wardrobe_equip");
        bank.sfxStickerUnlock = LoadClip(SfxFolder, "sfx_sticker_unlock");
        bank.sfxGrandPrizeBell = LoadClip(SfxFolder, "sfx_grand_prize_bell");
        bank.sfxQuizCorrect = LoadClip(SfxFolder, "sfx_quiz_correct");
        bank.sfxQuizWrong = LoadClip(SfxFolder, "sfx_quiz_wrong");

        // AR & Chapters SFX
        bank.sfxScanFound = LoadClip(SfxFolder, "sfx_ar_scan_found");
        bank.sfxC1MiloTap = LoadClip(SfxFolder, "sfx_c1_milo_tap");
        bank.sfxC1PaperWhoosh = LoadClip(SfxFolder, "sfx_c1_paper_whoosh");
        bank.sfxC1BoxPop = LoadClip(SfxFolder, "sfx_c1_box_pop");
        bank.sfxC1PieceGrab = LoadClip(SfxFolder, "sfx_c1_piece_grab");
        bank.sfxC1SnapZone = LoadClip(SfxFolder, "sfx_c1_snap_zone");
        bank.sfxC1PieceSnap = LoadClip(SfxFolder, "sfx_c1_piece_snap");
        bank.sfxC1PieceDetach = LoadClip(SfxFolder, "sfx_c1_piece_detach");
        bank.sfxC1Complete = LoadClip(SfxFolder, "sfx_c1_complete");

        bank.sfxC2EngineLoop = LoadClip(SfxFolder, "sfx_c2_engine_loop");
        bank.sfxC2LetterCollect = LoadClip(SfxFolder, "sfx_c2_letter_collect");
        bank.sfxC2ObstacleHit = LoadClip(SfxFolder, "sfx_c2_obstacle_hit");
        bank.sfxC2Milestone = LoadClip(SfxFolder, "sfx_c2_milestone");
        bank.sfxC2WinBell = LoadClip(SfxFolder, "sfx_c2_win_bell");

        EditorUtility.SetDirty(bank);

        var defaults = AppDefaultsInspector.ProjectDefaults;
        if (defaults != null && defaults.audioBank != bank)
        {
            defaults.audioBank = bank;
            EditorUtility.SetDirty(defaults);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void ConfigureAudioImporters(string folder, bool isBgm)
    {
        if (!AssetDatabase.IsValidFolder(folder))
            return;

        foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!(AssetImporter.GetAtPath(path) is AudioImporter importer))
                continue;

            bool isLoopSfx = !isBgm && Path.GetFileNameWithoutExtension(path) == "sfx_c2_engine_loop";
            AudioImporterSampleSettings desired = importer.defaultSampleSettings;
            desired.loadType = isBgm ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            desired.compressionFormat = isLoopSfx ? AudioCompressionFormat.ADPCM : AudioCompressionFormat.Vorbis;
            desired.quality = isBgm ? 0.55f : 0.78f;

            bool changed = !importer.forceToMono
                || importer.defaultSampleSettings.loadType != desired.loadType
                || importer.defaultSampleSettings.compressionFormat != desired.compressionFormat
                || Mathf.Abs(importer.defaultSampleSettings.quality - desired.quality) > 0.01f;

            if (changed)
            {
                importer.forceToMono = true;
                importer.defaultSampleSettings = desired;
                importer.SaveAndReimport();
            }
        }
    }

    private static AudioClip LoadClip(string folder, string fileNameWithoutExt)
    {
        if (!AssetDatabase.IsValidFolder(folder))
            return null;
        string[] exts = { ".wav", ".ogg", ".mp3", ".aiff" };
        for (int i = 0; i < exts.Length; i++)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{folder}/{fileNameWithoutExt}{exts[i]}");
            if (clip != null)
                return clip;
        }
        return null;
    }
}
