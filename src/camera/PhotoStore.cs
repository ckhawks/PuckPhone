using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace PuckPhone;

// Photos on disk in <game>/config/PuckPhone/photos, with small thumbnails beside them in
// thumbs/. Saving (filter, JPEG encode, file write) runs on a worker thread. Thumbnail textures
// are loaded on demand, one per frame, and cached until the Camera app is left.
public static class PhotoStore
{
    public const int PHOTO_WIDTH = 960;
    public const int PHOTO_HEIGHT = 1280;
    public const int THUMB_WIDTH = 120;
    public const int THUMB_HEIGHT = 160;
    const int JPG_QUALITY = 92;

    public static string Folder => Path.Combine(PhoneConfig.Directory, "photos");
    static string ThumbFolder => Path.Combine(Folder, "thumbs");

    // Bumped when photos are added or removed, so open screens know to rebuild.
    public static int Revision { get; private set; }
    public static bool Saving => saving > 0;

    class Saved
    {
        public string Path;
        public byte[] Thumb;
    }

    static List<string> photos;
    static readonly Dictionary<string, Texture2D> thumbs = new Dictionary<string, Texture2D>();
    static readonly List<string> wanted = new List<string>();
    static readonly ConcurrentQueue<Saved> saved = new ConcurrentQueue<Saved>();
    static volatile int saving;

    // A save still running on a worker finishes writing its file; its thumbnail is dropped.
    public static void Reset()
    {
        photos = null;
        Cleanup.DestroyTextures(thumbs);
        wanted.Clear();
        while (saved.TryDequeue(out _))
        {
        }
    }

    // Newest first.
    public static IReadOnlyList<string> Photos
    {
        get
        {
            if (photos == null)
            {
                Refresh();
            }
            return photos;
        }
    }

    public static string Latest => Photos.Count > 0 ? Photos[0] : null;

    public static void Refresh()
    {
        try
        {
            photos = Directory.Exists(Folder)
                ? Directory.GetFiles(Folder)
                    .Where(f => f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                    .ToList()
                : new List<string>();
        }
        catch (Exception e)
        {
            Plugin.LogError($"Could not list photos: {e.Message}");
            photos = new List<string>();
        }
        Revision++;
    }

    // Takes ownership of the pixel buffer (bottom-up RGBA, sRGB).
    public static void Save(byte[] rgba, int width, int height, PhotoFilter filter)
    {
        string path = Path.Combine(Folder, PhotoMath.PhotoName(DateTime.Now));
        string thumbPath = Path.Combine(ThumbFolder, Path.GetFileName(path));
        System.Threading.Interlocked.Increment(ref saving);
        Task.Run(() =>
        {
            try
            {
                PhotoMath.ApplyFilter(rgba, filter);
                byte[] jpg = ImageConversion.EncodeArrayToJPG(rgba, GraphicsFormat.R8G8B8A8_SRGB, (uint)width, (uint)height, 0, JPG_QUALITY);
                byte[] small = PhotoMath.Downscale(rgba, width, height, THUMB_WIDTH, THUMB_HEIGHT);
                byte[] smallJpg = ImageConversion.EncodeArrayToJPG(small, GraphicsFormat.R8G8B8A8_SRGB, THUMB_WIDTH, THUMB_HEIGHT, 0, 85);
                Directory.CreateDirectory(ThumbFolder);
                File.WriteAllBytes(path, jpg);
                File.WriteAllBytes(thumbPath, smallJpg);
                saved.Enqueue(new Saved { Path = path, Thumb = small });
            }
            catch (Exception e)
            {
                Plugin.LogError($"Could not save photo: {e.Message}");
            }
            finally
            {
                System.Threading.Interlocked.Decrement(ref saving);
            }
        });
    }

    // Main thread: picks up finished saves and loads at most one wanted thumbnail.
    public static void Tick()
    {
        bool added = false;
        while (saved.TryDequeue(out Saved done))
        {
            Texture2D texture = new Texture2D(THUMB_WIDTH, THUMB_HEIGHT, TextureFormat.RGBA32, false);
            texture.name = "PuckPhonePhotoThumb";
            texture.LoadRawTextureData(done.Thumb);
            texture.Apply(false, true);
            Forget(done.Path);
            thumbs[done.Path] = texture;
            added = true;
            Plugin.Log($"Saved photo {done.Path}");
        }
        if (added)
        {
            Refresh();
        }
        if (wanted.Count > 0)
        {
            string path = wanted[0];
            wanted.RemoveAt(0);
            if (!thumbs.ContainsKey(path))
            {
                thumbs[path] = LoadThumb(path);
            }
        }
    }

    // Cached thumbnail, or null while it is queued to load. A failed load caches null too,
    // so a broken file is not retried every frame.
    public static Texture2D Thumb(string path)
    {
        if (path == null)
        {
            return null;
        }
        if (thumbs.TryGetValue(path, out Texture2D texture))
        {
            return texture;
        }
        if (!wanted.Contains(path))
        {
            wanted.Add(path);
        }
        return null;
    }

    public static bool HasThumb(string path)
    {
        return path != null && thumbs.ContainsKey(path);
    }

    // Full-size texture for the viewer; the caller destroys it.
    public static Texture2D LoadFull(string path)
    {
        try
        {
            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            texture.name = "PuckPhonePhoto";
            if (texture.LoadImage(File.ReadAllBytes(path), true))
            {
                return texture;
            }
            UnityEngine.Object.Destroy(texture);
        }
        catch (Exception e)
        {
            Plugin.LogError($"Could not open photo {path}: {e.Message}");
        }
        return null;
    }

    public static bool Delete(string path)
    {
        try
        {
            File.Delete(path);
            string thumb = Path.Combine(ThumbFolder, Path.GetFileName(path));
            if (File.Exists(thumb))
            {
                File.Delete(thumb);
            }
        }
        catch (Exception e)
        {
            Plugin.LogError($"Could not delete photo {path}: {e.Message}");
            return false;
        }
        Forget(path);
        Refresh();
        return true;
    }

    // Leaving the app: keep only the newest thumbnail (the camera's corner preview).
    public static void ReleaseThumbs()
    {
        string keep = photos != null && photos.Count > 0 ? photos[0] : null;
        foreach (string path in thumbs.Keys.ToList())
        {
            if (path != keep)
            {
                Forget(path);
            }
        }
        wanted.Clear();
    }

    static void Forget(string path)
    {
        if (thumbs.TryGetValue(path, out Texture2D texture) && texture != null)
        {
            UnityEngine.Object.Destroy(texture);
        }
        thumbs.Remove(path);
        wanted.Remove(path);
    }

    static Texture2D LoadThumb(string path)
    {
        string thumbPath = Path.Combine(ThumbFolder, Path.GetFileName(path));
        try
        {
            if (File.Exists(thumbPath))
            {
                Texture2D small = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                small.name = "PuckPhonePhotoThumb";
                if (small.LoadImage(File.ReadAllBytes(thumbPath), true))
                {
                    return small;
                }
                UnityEngine.Object.Destroy(small);
            }
            // A photo without a thumbnail (added by hand, or thumbs deleted): shrink it on the GPU
            // once and write the thumbnail for next time.
            Texture2D full = LoadFull(path);
            if (full == null)
            {
                return null;
            }
            RenderTexture rt = RenderTexture.GetTemporary(THUMB_WIDTH, THUMB_HEIGHT, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;
            Graphics.Blit(full, rt);
            RenderTexture.active = rt;
            Texture2D thumb = new Texture2D(THUMB_WIDTH, THUMB_HEIGHT, TextureFormat.RGBA32, false);
            thumb.name = "PuckPhonePhotoThumb";
            thumb.ReadPixels(new Rect(0, 0, THUMB_WIDTH, THUMB_HEIGHT), 0, 0);
            thumb.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            UnityEngine.Object.Destroy(full);
            Directory.CreateDirectory(ThumbFolder);
            File.WriteAllBytes(thumbPath, thumb.EncodeToJPG(85));
            return thumb;
        }
        catch (Exception e)
        {
            Plugin.LogError($"Could not load thumbnail for {path}: {e.Message}");
            return null;
        }
    }
}
