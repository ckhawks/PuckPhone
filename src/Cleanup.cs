using System.Collections.Generic;
using UnityEngine;

namespace PuckPhone;

// Undoing everything the mod made, for when it is disabled without restarting the game.
public static class Cleanup
{
    public static void DestroyTextures<TKey>(Dictionary<TKey, Texture2D> textures)
    {
        foreach (Texture2D texture in textures.Values)
        {
            if (texture != null)
            {
                Object.Destroy(texture);
            }
        }
        textures.Clear();
    }

    // Static caches outlive the phone's GameObject. Run after it is destroyed.
    public static void ClearStatics()
    {
        CameraScreen.Reset();
        PhotoViewScreen.Reset();
        PhotoStore.Reset();
        ReskinShop.Reset();
        MemesScreen.Reset();
        DashScreen.Reset();
        ChessNet.Reset();
        ChessAiSave.Reset();
        Textures.Reset();
        Wallpapers.Reset();
        PhoneFont.Reset();
    }
}
