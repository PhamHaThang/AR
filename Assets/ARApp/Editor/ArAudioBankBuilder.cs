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

        ConfigureAudioImporters(AudioRoot, isBgm: false, rootMixedFolder: true);
        ConfigureAudioImporters(BgmFolder, isBgm: true);
        ConfigureAudioImporters(SfxFolder, isBgm: false);

        var bank = AssetDatabase.LoadAssetAtPath<ArAudioBank>(BankPath);
        if (bank == null)
        {
            bank = ScriptableObject.CreateInstance<ArAudioBank>();
            AssetDatabase.CreateAsset(bank, BankPath);
        }

        // BGM (prefer specific folder clips, fall back to root clips like BGM_outside)
        AudioClip rootOutsideBgm = LoadClip(AudioRoot, "BGM_outside");
        bank.bgmMenuCalm = LoadClip(BgmFolder, "bgm_menu_calm") ?? rootOutsideBgm;
        bank.bgmScanAmbient = LoadClip(BgmFolder, "bgm_scan_ambient");
        bank.bgmC1Workshop = LoadClip(BgmFolder, "bgm_c1_workshop");
        bank.bgmC2Sunny = LoadClip(BgmFolder, "bgm_c2_sunny");
        bank.bgmQuiz = LoadClip(BgmFolder, "bgm_quiz") ?? bank.bgmMenuCalm;

        // Reuse source clips across actions. Each slot can still take a dedicated override.
        AudioClip chapterWin = LoadClip(SfxFolder, "sfx_win");
        AudioClip pop = LoadClip(SfxFolder, "sfx_c1_milo_tap");
        AudioClip chime = LoadClip(SfxFolder, "sfx_ar_scan_found");
        bank.sfxButtonTap = LoadClip(AudioRoot, "SFX_btn");
        bank.sfxIntroSparkle = LoadClip(SfxFolder, "sfx_intro");
        bank.sfxErrorShake = LoadClip(SfxFolder, "sfx_error");
        bank.sfxWardrobeEquip = LoadClip(SfxFolder, "sfx_wardrobe_equip") ?? pop;
        bank.sfxGrandPrizeBell = LoadClip(SfxFolder, "sfx_grand_prize_bell");
        bank.sfxStickerUnlock = LoadClip(SfxFolder, "sfx_sticker_unlock") ?? bank.sfxGrandPrizeBell;
        bank.sfxStickerRepeat = LoadClip(SfxFolder, "sfx_sticker_repeat") ?? pop;
        bank.sfxQuizCorrect = LoadClip(SfxFolder, "sfx_quiz_correct") ?? bank.sfxGrandPrizeBell;
        bank.sfxQuizWrong = LoadClip(SfxFolder, "sfx_quiz_wrong") ?? bank.sfxErrorShake;

        // AR & Chapters SFX
        bank.sfxScanFound = chime;
        bank.sfxC1MiloTap = pop;
        bank.sfxC1PaperWhoosh = LoadClip(SfxFolder, "sfx_c1_paper_whoosh");
        bank.sfxC1BoxPop = LoadClip(SfxFolder, "sfx_c1_box_pop") ?? pop;
        bank.sfxC1PieceGrab = LoadClip(SfxFolder, "sfx_c1_piece_grab") ?? pop;
        // Entering the slot already has a glow and haptic pulse. Only a successful drop clicks.
        bank.sfxC1SnapZone = LoadClip(SfxFolder, "sfx_c1_snap_zone");
        bank.sfxC1PieceSnap = pop;
        bank.sfxC1PieceDetach = LoadClip(SfxFolder, "sfx_c1_piece_detach") ?? pop;
        bank.sfxC1Complete = LoadClip(SfxFolder, "sfx_c1_complete") ?? chapterWin;

        bank.sfxC2LetterCollect = LoadClip(SfxFolder, "sfx_c2_letter_collect") ?? pop;
        bank.sfxC2ObstacleHit = LoadClip(SfxFolder, "sfx_obstacle_hit");
        bank.sfxC2ObstacleWood = LoadClip(SfxFolder, "sfx_obstacle_wood");
        bank.sfxC2ObstacleBush = LoadClip(SfxFolder, "sfx_obstacle_bush");
        bank.sfxC2Milestone = LoadClip(SfxFolder, "sfx_c2_milestone") ?? chime;
        bank.sfxC2WinBell = LoadClip(SfxFolder, "sfx_c2_win_bell") ?? chapterWin;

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

    private static void ConfigureAudioImporters(string folder, bool isBgm, bool rootMixedFolder = false)
    {
        if (!AssetDatabase.IsValidFolder(folder))
            return;

        foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (rootMixedFolder && Path.GetDirectoryName(path)?.Replace('\\', '/') != folder)
                continue;
            if (!(AssetImporter.GetAtPath(path) is AudioImporter importer))
                continue;

            string baseName = Path.GetFileNameWithoutExtension(path);
            bool clipIsBgm = isBgm || baseName.StartsWith("BGM", System.StringComparison.OrdinalIgnoreCase);
            AudioImporterSampleSettings desired = importer.defaultSampleSettings;
            desired.loadType = clipIsBgm ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            desired.compressionFormat = AudioCompressionFormat.Vorbis;
            desired.quality = clipIsBgm ? 0.55f : 0.78f;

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
