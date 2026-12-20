using System;
using System.Collections.Generic;
using System.IO;
using Steamworks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PuckPhone;

// Contact pictures. Best: a portrait of the player's real in-game head (TRL has already put
// their cosmetics on it), taken while they are on your server and saved to disk. Until then,
// their Steam profile picture. Ui.Avatar falls back to a colored initial when neither exists.
public class PhoneAvatars : IDisposable
{
    public static PhoneAvatars Instance { get; private set; }

    const int PORTRAIT_SIZE = 128;
    const double PORTRAIT_MAX_AGE_HOURS = 24;

    readonly Action changed;
    readonly Func<IEnumerable<string>> wanted;
    readonly Dictionary<string, Texture2D> portraits = new Dictionary<string, Texture2D>();
    readonly Dictionary<string, Texture2D> steamPictures = new Dictionary<string, Texture2D>();
    readonly HashSet<string> steamRequested = new HashSet<string>();
    readonly HashSet<string> diskChecked = new HashSet<string>();
    readonly Dictionary<string, DateTime> portraitTaken = new Dictionary<string, DateTime>();
    GameObject cameraObject;
    Camera camera;
    RenderTexture target;
    float nextPortraitAt;
    float nextSteamPoll;

    // "avatars2": the first portraits were framed too tight, so those are taken again.
    static string Folder => Path.Combine(PhoneConfig.Directory, "avatars2");

    public PhoneAvatars(Action changed, Func<IEnumerable<string>> wanted)
    {
        Instance = this;
        this.changed = changed;
        this.wanted = wanted;
    }

    public void Dispose()
    {
        if (Instance == this)
        {
            Instance = null;
        }
        if (cameraObject != null)
        {
            UnityEngine.Object.Destroy(cameraObject);
        }
        if (target != null)
        {
            target.Release();
            UnityEngine.Object.Destroy(target);
        }
        Cleanup.DestroyTextures(portraits);
        Cleanup.DestroyTextures(steamPictures);
    }

    // The best picture we have for this player, or null.
    public Texture2D Get(string steamId)
    {
        if (string.IsNullOrEmpty(steamId))
        {
            return null;
        }
        if (!diskChecked.Contains(steamId))
        {
            diskChecked.Add(steamId);
            LoadFromDisk(steamId);
        }
        if (portraits.TryGetValue(steamId, out Texture2D portrait))
        {
            return portrait;
        }
        if (steamPictures.TryGetValue(steamId, out Texture2D picture))
        {
            return picture;
        }
        if (steamId.Length == 17 && SteamManager.IsInitialized && !steamRequested.Contains(steamId))
        {
            steamRequested.Add(steamId);
            // Downloads their persona (incl. avatar) if Steam does not have it yet.
            if (ulong.TryParse(steamId, out ulong raw))
            {
                SteamFriends.RequestUserInformation(new CSteamID(raw), false);
            }
        }
        return null;
    }

    // Main thread, every frame.
    public void Tick()
    {
        if (Time.unscaledTime >= nextSteamPoll)
        {
            nextSteamPoll = Time.unscaledTime + 1f;
            PollSteamPictures();
        }
        if (Time.unscaledTime >= nextPortraitAt)
        {
            nextPortraitAt = Time.unscaledTime + 3f;
            TakeOnePortrait();
        }
    }

    void PollSteamPictures()
    {
        if (!SteamManager.IsInitialized)
        {
            return;
        }
        bool any = false;
        foreach (string id in steamRequested)
        {
            if (steamPictures.ContainsKey(id) || !ulong.TryParse(id, out ulong raw))
            {
                continue;
            }
            int handle = SteamFriends.GetLargeFriendAvatar(new CSteamID(raw));
            if (handle <= 0 || !SteamUtils.GetImageSize(handle, out uint width, out uint height) || width == 0)
            {
                continue;
            }
            byte[] rgba = new byte[width * height * 4];
            if (!SteamUtils.GetImageRGBA(handle, rgba, rgba.Length))
            {
                continue;
            }
            // Steam rows go top to bottom; Unity textures bottom to top.
            Texture2D texture = new Texture2D((int)width, (int)height, TextureFormat.RGBA32, false);
            int stride = (int)width * 4;
            byte[] flipped = new byte[rgba.Length];
            for (int y = 0; y < height; y++)
            {
                Buffer.BlockCopy(rgba, y * stride, flipped, ((int)height - 1 - y) * stride, stride);
            }
            texture.LoadRawTextureData(flipped);
            texture.Apply();
            steamPictures[id] = texture;
            any = true;
        }
        if (any)
        {
            changed();
        }
    }

    void LoadFromDisk(string steamId)
    {
        string path = Path.Combine(Folder, steamId + ".png");
        try
        {
            if (!File.Exists(path))
            {
                return;
            }
            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (texture.LoadImage(File.ReadAllBytes(path)))
            {
                portraits[steamId] = texture;
                portraitTaken[steamId] = File.GetLastWriteTimeUtc(path);
            }
        }
        catch (Exception e)
        {
            Plugin.LogError($"Could not load avatar {path}: {e.Message}");
        }
    }

    // One player per call: someone we care about who is on this server and has no fresh portrait.
    void TakeOnePortrait()
    {
        if (GlobalStateManager.UIPhase != UIPhase.Playing)
        {
            return;
        }
        foreach (string id in wanted())
        {
            if (portraitTaken.TryGetValue(id, out DateTime taken) && (DateTime.UtcNow - taken).TotalHours < PORTRAIT_MAX_AGE_HOURS)
            {
                continue;
            }
            Get(id);
            if (portraitTaken.TryGetValue(id, out taken) && (DateTime.UtcNow - taken).TotalHours < PORTRAIT_MAX_AGE_HOURS)
            {
                continue;
            }
            Player player = PlayerRegistry.GetPlayerBySteamId(id);
            if (player == null || !player.IsCharacterSpawned || player.PlayerBody == null)
            {
                continue;
            }
            if (Photograph(player))
            {
                changed();
            }
            return;
        }
    }

    bool Photograph(Player player)
    {
        PlayerBody body = player.PlayerBody;
        Transform head = body.PlayerMesh != null && body.PlayerMesh.PlayerHead != null ? body.PlayerMesh.PlayerHead.transform : null;
        BaseCamera active = CameraManager.GetActiveCamera();
        Camera game = active != null && active.UnityCamera != null ? active.UnityCamera : Camera.main;
        if (head == null || game == null)
        {
            return false;
        }
        EnsureCamera(game);
        Vector3 forward = Vector3.ProjectOnPlane(body.transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f)
        {
            return false;
        }
        // Head and a bit of shoulder, so it still reads as a player at 26 px.
        Vector3 target3 = head.position + Vector3.up * 0.02f;
        cameraObject.transform.position = target3 + forward * 1.6f + Vector3.up * 0.12f;
        cameraObject.transform.LookAt(target3);

        // Your own body is hidden in first person; show it for the shot.
        bool[] restore = null;
        MeshRendererHider hider = player.IsLocalPlayer ? body.MeshRendererHider : null;
        if (hider != null && hider.meshRenderers != null)
        {
            restore = new bool[hider.meshRenderers.Count];
            for (int i = 0; i < restore.Length; i++)
            {
                MeshRenderer r = hider.meshRenderers[i];
                restore[i] = r != null && r.enabled;
                if (r != null)
                {
                    r.enabled = true;
                }
            }
        }
        try
        {
            RenderPipeline.StandardRequest request = new RenderPipeline.StandardRequest { destination = target };
            if (!RenderPipeline.SupportsRenderRequest(camera, request))
            {
                return false;
            }
            RenderPipeline.SubmitRenderRequest(camera, request);
        }
        catch (Exception e)
        {
            Plugin.LogError($"Portrait render failed: {e.Message}");
            return false;
        }
        finally
        {
            if (restore != null)
            {
                for (int i = 0; i < restore.Length; i++)
                {
                    if (hider.meshRenderers[i] != null)
                    {
                        hider.meshRenderers[i].enabled = restore[i];
                    }
                }
            }
        }

        // Small enough to read back right away.
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        Texture2D portrait = new Texture2D(PORTRAIT_SIZE, PORTRAIT_SIZE, TextureFormat.RGBA32, false);
        portrait.ReadPixels(new Rect(0, 0, PORTRAIT_SIZE, PORTRAIT_SIZE), 0, 0);
        portrait.Apply();
        RenderTexture.active = previous;

        string id = player.SteamId;
        if (portraits.TryGetValue(id, out Texture2D old) && old != null)
        {
            UnityEngine.Object.Destroy(old);
        }
        portraits[id] = portrait;
        portraitTaken[id] = DateTime.UtcNow;
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllBytes(Path.Combine(Folder, id + ".png"), portrait.EncodeToPNG());
        }
        catch (Exception e)
        {
            Plugin.LogError($"Could not save avatar for {id}: {e.Message}");
        }
        return true;
    }

    void EnsureCamera(Camera game)
    {
        if (camera == null)
        {
            cameraObject = new GameObject("PuckPhonePortraitCamera");
            UnityEngine.Object.DontDestroyOnLoad(cameraObject);
            camera = cameraObject.AddComponent<Camera>();
            target = new RenderTexture(PORTRAIT_SIZE, PORTRAIT_SIZE, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            target.Create();
        }
        camera.CopyFrom(game);
        camera.enabled = false;
        camera.targetTexture = target;
        camera.fieldOfView = 30f;
        camera.nearClipPlane = 0.05f;
        UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
        UniversalAdditionalCameraData source = game.GetComponent<UniversalAdditionalCameraData>();
        if (data != null && source != null)
        {
            data.renderType = CameraRenderType.Base;
            data.renderPostProcessing = source.renderPostProcessing;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
        }
    }
}
