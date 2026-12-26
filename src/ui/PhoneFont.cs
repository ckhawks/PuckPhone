using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace PuckPhone;

// The phone's own font, Inter (assets/fonts, SIL Open Font License). The game ships one condensed
// bold font, so with it nothing on the phone could be lighter than anything else. Bold labels use
// the semibold cut. Letters Inter lacks fall back to the game's font and then the system's.
public static class PhoneFont
{
    static FontAsset regular;
    static FontAsset semiBold;
    static bool failed;

    public static void Reset()
    {
        Destroy(ref regular);
        Destroy(ref semiBold);
        failed = false;
    }

    // Puts the font on the phone. The game's font stays when ours can't be made.
    public static void Apply(VisualElement root, FontDefinition gameFont)
    {
        if (regular == null && !failed)
        {
            Load(gameFont.fontAsset);
        }
        root.style.unityFontDefinition = regular != null ? FontDefinition.FromSDFFont(regular) : gameFont;
    }

    static void Load(FontAsset gameFont)
    {
        try
        {
            regular = Create("Inter-Regular.ttf");
            semiBold = Create("Inter-SemiBold.ttf");
            if (regular == null || semiBold == null)
            {
                throw new InvalidOperationException("the font asset was not created");
            }
            // Slot n is weight n * 100. Bold text looks up 700.
            regular.fontWeightTable[7].regularTypeface = semiBold;
            if (gameFont != null)
            {
                regular.fallbackFontAssetTable = new List<FontAsset> { gameFont };
                semiBold.fallbackFontAssetTable = new List<FontAsset> { gameFont };
            }
        }
        catch (Exception e)
        {
            Plugin.LogError($"Could not load the phone's font, using the game's: {e.Message}");
            Reset();
            failed = true;
        }
    }

    // Unity reads fonts from a path, so the embedded file is written out first.
    static FontAsset Create(string file)
    {
        string path = Path.Combine(Application.temporaryCachePath, "PuckPhone-" + file);
        using (Stream source = typeof(PhoneFont).Assembly.GetManifestResourceStream("PuckPhone.fonts." + file))
        {
            if (source == null)
            {
                throw new FileNotFoundException("missing from the DLL", file);
            }
            if (!File.Exists(path) || new FileInfo(path).Length != source.Length)
            {
                using FileStream target = File.Create(path);
                source.CopyTo(target);
            }
        }
        FontAsset asset = FontAsset.CreateFontAsset(path, 0, 72, 8, GlyphRenderMode.SDFAA, 1024, 1024);
        if (asset != null)
        {
            asset.name = "PuckPhone " + file;
            asset.hideFlags = HideFlags.HideAndDontSave;
            asset.isMultiAtlasTexturesEnabled = true;
            // Creating it from a path logs a harmless "Unable to load font face" warning: Unity sets the
            // font up before it stores the path. Set it up again now that it can read the file.
            asset.ReadFontAssetDefinition();
        }
        return asset;
    }

    static void Destroy(ref FontAsset asset)
    {
        if (asset != null)
        {
            UnityEngine.Object.Destroy(asset);
        }
        asset = null;
    }
}
