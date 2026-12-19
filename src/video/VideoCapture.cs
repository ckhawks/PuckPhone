using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PuckPhone;

public enum PhoneCameraMode
{
    Selfie,
    Forward,
    Helmet,
    Stick,
}

// The phone's camera while a call is live. Renders a small portrait frame a few times a second
// with a one-off render request, reads it back from the GPU without stalling, and JPEG-encodes it
// on a worker thread. Encoded frames are picked up on the main thread with TryTakeFrame.
public class VideoCapture : IDisposable
{
    public const int WIDTH = 240;
    public const int HEIGHT = 320;

    // Header on every video frame sent to the relay: kind byte, then the camera mode.
    public const byte FRAME_KIND_VIDEO = 1;

    public PhoneCameraMode Mode = PhoneCameraMode.Selfie;
    // Lens zoom on top of each mode's own field of view; below 1 is wide angle.
    public float Zoom = 1f;
    // 0..1 voice level of the local player, to animate the head while talking.
    public System.Func<float> TalkLevel;
    public RenderTexture Preview => texture;
    public GameObject GameObject => cameraObject;
    // The render pipeline refused or threw; nothing will render again.
    public bool Failed => renderFailed;

    readonly PhoneConfig config;
    readonly GameObject cameraObject;
    readonly Camera camera;
    readonly RenderTexture texture;
    readonly ConcurrentQueue<byte[]> encoded = new ConcurrentQueue<byte[]>();
    float nextFrameAt;
    // Set on the main thread, cleared by the encode worker.
    volatile bool busy;
    bool loggedPlacement;
    bool renderFailed;

    // Stats for the log, so frame cost can be checked in game.
    readonly object statsLock = new object();
    int framesEncoded;
    double encodeMsTotal;
    float statsLoggedAt;

    // The Camera app uses its own instance with a larger preview and no encoding.
    public VideoCapture(PhoneConfig config, int width = WIDTH, int height = HEIGHT, string name = "PuckPhoneCamera")
    {
        this.config = config;
        cameraObject = new GameObject(name);
        UnityEngine.Object.DontDestroyOnLoad(cameraObject);
        camera = cameraObject.AddComponent<Camera>();
        camera.enabled = false;
        texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        texture.name = name;
        texture.Create();
        statsLoggedAt = Time.unscaledTime;
    }

    public void Dispose()
    {
        if (cameraObject != null)
        {
            UnityEngine.Object.Destroy(cameraObject);
        }
        if (texture != null)
        {
            texture.Release();
            UnityEngine.Object.Destroy(texture);
        }
    }

    public bool TryTakeFrame(out byte[] frame)
    {
        return encoded.TryDequeue(out frame);
    }

    // Main thread, late in the frame so the player and game camera have moved.
    public void LateTick()
    {
        if (busy || renderFailed || Time.unscaledTime < nextFrameAt)
        {
            return;
        }
        nextFrameAt = Time.unscaledTime + 1f / Mathf.Clamp(config.videoFps, 1f, 20f);
        if (!Render(texture))
        {
            return;
        }
        busy = true;
        AsyncGPUReadback.Request(texture, 0, TextureFormat.RGBA32, OnReadback);
    }

    // Viewfinder only: renders into Preview at the given rate, no readback.
    public bool PreviewTick(float fps)
    {
        if (renderFailed || Time.unscaledTime < nextFrameAt)
        {
            return false;
        }
        nextFrameAt = Time.unscaledTime + 1f / Mathf.Max(1f, fps);
        return Render(texture);
    }

    // One still at a larger size, read back synchronously. Rows are bottom-up RGBA, sRGB.
    public byte[] CapturePhoto(int width, int height)
    {
        RenderTexture shot = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Texture2D read = null;
        RenderTexture previous = RenderTexture.active;
        try
        {
            photo = true;
            if (!Render(shot))
            {
                return null;
            }
            RenderTexture.active = shot;
            read = new Texture2D(width, height, TextureFormat.RGBA32, false);
            read.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            return read.GetRawTextureData<byte>().ToArray();
        }
        finally
        {
            photo = false;
            RenderTexture.active = previous;
            camera.targetTexture = texture;
            RenderTexture.ReleaseTemporary(shot);
            if (read != null)
            {
                UnityEngine.Object.Destroy(read);
            }
        }
    }

    bool photo;

    bool Render(RenderTexture target)
    {
        Camera gameCamera = GameCamera();
        if (gameCamera == null)
        {
            return false;
        }

        // Match the game's camera (culling, clear, post-processing), then place our own.
        camera.CopyFrom(gameCamera);
        camera.enabled = false;
        camera.targetTexture = target;
        camera.ResetAspect();
        camera.depth = gameCamera.depth - 1;
        CopyUrpSettings(gameCamera);

        PlayerBody body = LocalBody();
        // In the menu there is no in-game body, but the locker room shows your player model.
        if (Mode == PhoneCameraMode.Selfie && body == null && LockerRoomHead() is Transform lockerHead)
        {
            PlaceMenuSelfie(lockerHead, gameCamera.transform);
            ApplyZoom();
            return Submit(target);
        }
        bool selfie = Mode == PhoneCameraMode.Selfie && body != null;
        MeshRendererHider hider = selfie ? body.MeshRendererHider : null;
        bool[] wasEnabled = null;
        Transform talkingHead = null;
        Quaternion headRotation = Quaternion.identity;
        if (selfie)
        {
            PlaceSelfie(body, gameCamera.transform);
            // Talking: nod the head a little with your voice, only for this frame of video.
            float level = TalkLevel != null ? TalkLevel() : 0f;
            if (level > 0.05f && body.PlayerMesh != null && body.PlayerMesh.PlayerHead != null)
            {
                talkingHead = body.PlayerMesh.PlayerHead.transform;
                headRotation = talkingHead.localRotation;
                float t = Time.unscaledTime;
                float nod = level * (6f * Mathf.Sin(t * 17f) + 3f * Mathf.Sin(t * 7.3f));
                float tilt = level * 4f * Mathf.Sin(t * 5.1f);
                talkingHead.localRotation = headRotation * Quaternion.Euler(nod, tilt, 0f);
            }
            // First person hides your own body from the game camera; the selfie needs it.
            if (hider != null && hider.meshRenderers != null)
            {
                wasEnabled = new bool[hider.meshRenderers.Count];
                for (int i = 0; i < hider.meshRenderers.Count; i++)
                {
                    MeshRenderer renderer = hider.meshRenderers[i];
                    wasEnabled[i] = renderer != null && renderer.enabled;
                    if (renderer != null)
                    {
                        renderer.enabled = true;
                    }
                }
            }
        }
        else if (Mode == PhoneCameraMode.Helmet && body != null && PlaceHelmet(body, gameCamera.transform))
        {
            // The helmet and shoulders are part of the shot, so show the body.
            hider = body.MeshRendererHider;
            wasEnabled = ShowBody(hider);
        }
        else if (Mode == PhoneCameraMode.Stick && PlaceStick(body))
        {
            hider = body != null ? body.MeshRendererHider : null;
            wasEnabled = ShowBody(hider);
        }
        else if (Mode == PhoneCameraMode.Forward && body != null && PlaceForward(body, gameCamera.transform))
        {
        }
        else
        {
            // No body (menus, spectating): what the player is looking at.
            cameraObject.transform.SetPositionAndRotation(gameCamera.transform.position, gameCamera.transform.rotation);
            camera.fieldOfView = gameCamera.fieldOfView;
        }

        ApplyZoom();
        try
        {
            if (!Submit(target))
            {
                return false;
            }
        }
        finally
        {
            if (talkingHead != null)
            {
                talkingHead.localRotation = headRotation;
            }
            if (wasEnabled != null)
            {
                for (int i = 0; i < wasEnabled.Length; i++)
                {
                    if (hider.meshRenderers[i] != null)
                    {
                        hider.meshRenderers[i].enabled = wasEnabled[i];
                    }
                }
            }
        }
        return true;
    }

    // Held out in front of the face, a little to the side, looking back at the head.
    void PlaceSelfie(PlayerBody body, Transform gameCamera)
    {
        Transform head = body.PlayerMesh != null && body.PlayerMesh.PlayerHead != null ? body.PlayerMesh.PlayerHead.transform : body.transform;
        // Anchored to the chest: like the game's PlayerMesh.LookAt, the torso turns half of the
        // look angle, at most 45 degrees. So small glances drift the camera with you, and when
        // you look behind you the caller sees the back of your head.
        Vector3 bodyForward = Vector3.ProjectOnPlane(body.transform.forward, Vector3.up);
        Vector3 lookForward = Vector3.ProjectOnPlane(gameCamera.forward, Vector3.up);
        if (bodyForward.sqrMagnitude < 0.0001f)
        {
            bodyForward = lookForward;
        }
        bodyForward.Normalize();
        float lookYaw = lookForward.sqrMagnitude > 0.0001f ? Vector3.SignedAngle(bodyForward, lookForward, Vector3.up) : 0f;
        float chestYaw = Mathf.Clamp(lookYaw * 0.5f, -45f, 45f);
        Vector3 forward = Quaternion.AngleAxis(chestYaw, Vector3.up) * bodyForward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 target = head.position + Vector3.up * config.selfieHeight;
        Vector3 position = target + forward * config.selfieDistance + right * config.selfieDistance * 0.15f + Vector3.up * config.selfieDistance * 0.1f;
        cameraObject.transform.position = position;
        cameraObject.transform.LookAt(target);
        camera.fieldOfView = 60f;
        if (!loggedPlacement)
        {
            loggedPlacement = true;
            Plugin.Log($"Selfie camera: head at {head.position}, camera at {position}, distance {config.selfieDistance} (tune selfieDistance/selfieHeight in config.json)");
        }
    }

    // Turns on the first-person-hidden body for this render; returns what to restore.
    static bool[] ShowBody(MeshRendererHider hider)
    {
        if (hider == null || hider.meshRenderers == null)
        {
            return null;
        }
        bool[] was = new bool[hider.meshRenderers.Count];
        for (int i = 0; i < hider.meshRenderers.Count; i++)
        {
            MeshRenderer renderer = hider.meshRenderers[i];
            was[i] = renderer != null && renderer.enabled;
            if (renderer != null)
            {
                renderer.enabled = true;
            }
        }
        return was;
    }

    // An action cam strapped to the top front of the helmet, wide angle, looking where you
    // look. Placed from the head's mesh bounds (helmet included), so it sits on the shell and
    // moves with the head instead of floating inside it.
    PlayerHead helmetHead;
    Renderer[] helmetRenderers;

    bool PlaceHelmet(PlayerBody body, Transform gameCamera)
    {
        PlayerHead head = body.PlayerMesh != null ? body.PlayerMesh.PlayerHead : null;
        if (head == null)
        {
            return false;
        }
        if (head != helmetHead || helmetRenderers == null)
        {
            helmetHead = head;
            helmetRenderers = head.GetComponentsInChildren<Renderer>(true);
        }
        Bounds bounds = new Bounds(head.transform.position, Vector3.zero);
        bool any = false;
        foreach (Renderer renderer in helmetRenderers)
        {
            if (renderer == null || !renderer.gameObject.activeInHierarchy)
            {
                continue;
            }
            if (any)
            {
                bounds.Encapsulate(renderer.bounds);
            }
            else
            {
                bounds = renderer.bounds;
                any = true;
            }
        }
        Vector3 forward = Vector3.ProjectOnPlane(gameCamera.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f)
        {
            forward = Vector3.ProjectOnPlane(body.transform.forward, Vector3.up);
        }
        forward.Normalize();
        float radius = Mathf.Max(bounds.extents.x, bounds.extents.z);
        Vector3 position = bounds.center + Vector3.up * (bounds.extents.y + 0.03f) + forward * radius * 0.35f;
        Smooth(position, Quaternion.LookRotation(gameCamera.forward, Vector3.up), 30f);
        camera.fieldOfView = 100f;
        return true;
    }

    // A selfie cam taped to the stick blade, looking back up at your body.
    // The stick swings and shakes with physics, so the camera follows it smoothly.
    Vector3 smoothedPosition;
    Quaternion smoothedRotation = Quaternion.identity;
    bool smoothedValid;
    PhoneCameraMode smoothedMode;
    float lastPlacedAt;

    void Smooth(Vector3 position, Quaternion rotation, float sharpness)
    {
        float dt = Time.unscaledTime - lastPlacedAt;
        lastPlacedAt = Time.unscaledTime;
        if (!smoothedValid || smoothedMode != Mode || dt > 0.5f)
        {
            smoothedPosition = position;
            smoothedRotation = rotation;
            smoothedValid = true;
            smoothedMode = Mode;
        }
        else
        {
            float k = 1f - Mathf.Exp(-sharpness * dt);
            smoothedPosition = Vector3.Lerp(smoothedPosition, position, k);
            smoothedRotation = Quaternion.Slerp(smoothedRotation, rotation, k);
        }
        cameraObject.transform.SetPositionAndRotation(smoothedPosition, smoothedRotation);
    }

    bool PlaceStick(PlayerBody body)
    {
        Player local = PlayerRegistry.LocalPlayer;
        Stick stick = local != null ? local.Stick : null;
        if (stick == null || body == null)
        {
            return false;
        }
        Transform head = body.PlayerMesh != null && body.PlayerMesh.PlayerHead != null ? body.PlayerMesh.PlayerHead.transform : body.transform;
        // Aim at the chest: two thirds of the way from the hips to the head.
        Vector3 target = Vector3.Lerp(body.transform.position, head.position, 0.65f);
        Vector3 position = stick.BladeHandlePosition + Vector3.up * 0.1f;
        Vector3 look = target - position;
        if (look.sqrMagnitude < 0.0001f)
        {
            return false;
        }
        Smooth(position, Quaternion.LookRotation(look, Vector3.up), 12f);
        camera.fieldOfView = 75f;
        return true;
    }

    // Forward: a phone held up in front of the chest, pointing where you look: lower and steadier than
    // your eyes, so it reads as a phone camera rather than a copy of your screen.
    bool PlaceForward(PlayerBody body, Transform gameCamera)
    {
        Transform head = body.PlayerMesh != null && body.PlayerMesh.PlayerHead != null ? body.PlayerMesh.PlayerHead.transform : null;
        if (head == null)
        {
            return false;
        }
        Vector3 look = gameCamera.forward;
        Vector3 flat = Vector3.ProjectOnPlane(look, Vector3.up).normalized;
        Vector3 position = head.position - Vector3.up * 0.3f + flat * 0.35f;
        Smooth(position, Quaternion.LookRotation(look, Vector3.up), 14f);
        camera.fieldOfView = 70f;
        return true;
    }

    // Face-on from the side the menu camera sees, so the player is centered in frame.
    void PlaceMenuSelfie(Transform head, Transform gameCamera)
    {
        Vector3 toCamera = Vector3.ProjectOnPlane(gameCamera.position - head.position, Vector3.up);
        if (toCamera.sqrMagnitude < 0.0001f)
        {
            toCamera = head.forward;
        }
        toCamera.Normalize();
        Vector3 target = head.position + Vector3.up * config.selfieHeight;
        Vector3 position = target + toCamera * config.selfieDistance + Vector3.up * config.selfieDistance * 0.08f;
        cameraObject.transform.position = position;
        cameraObject.transform.LookAt(target);
        camera.fieldOfView = 55f;
    }

    LockerRoomPlayer lockerRoomPlayer;
    float nextLockerSearch;

    Transform LockerRoomHead()
    {
        if (lockerRoomPlayer == null && Time.unscaledTime >= nextLockerSearch)
        {
            nextLockerSearch = Time.unscaledTime + 1f;
            lockerRoomPlayer = UnityEngine.Object.FindAnyObjectByType<LockerRoomPlayer>();
        }
        if (lockerRoomPlayer == null || !lockerRoomPlayer.isActiveAndEnabled)
        {
            return null;
        }
        PlayerHead head = lockerRoomPlayer.GetComponentInChildren<PlayerHead>();
        return head != null ? head.transform : lockerRoomPlayer.transform;
    }

    void ApplyZoom()
    {
        if (Mathf.Abs(Zoom - 1f) > 0.001f)
        {
            camera.fieldOfView = PhotoMath.ZoomedFov(camera.fieldOfView, Zoom);
        }
    }

    bool Submit(RenderTexture target)
    {
        try
        {
            RenderPipeline.StandardRequest request = new RenderPipeline.StandardRequest { destination = target };
            if (!RenderPipeline.SupportsRenderRequest(camera, request))
            {
                renderFailed = true;
                Plugin.LogError("This render pipeline does not support render requests; video is off.");
                return false;
            }
            RenderPipeline.SubmitRenderRequest(camera, request);
            return true;
        }
        catch (Exception e)
        {
            renderFailed = true;
            Plugin.LogError($"Phone camera render failed, video is off: {e.Message}");
            return false;
        }
    }

    void CopyUrpSettings(Camera gameCamera)
    {
        UniversalAdditionalCameraData source = gameCamera.GetComponent<UniversalAdditionalCameraData>();
        UniversalAdditionalCameraData target = camera.GetUniversalAdditionalCameraData();
        if (source == null || target == null)
        {
            return;
        }
        target.renderType = CameraRenderType.Base;
        target.renderPostProcessing = source.renderPostProcessing;
        // A still is a single frame, so it can afford proper antialiasing.
        target.antialiasing = photo ? AntialiasingMode.SubpixelMorphologicalAntiAliasing : AntialiasingMode.None;
        target.renderShadows = source.renderShadows;
        target.volumeLayerMask = source.volumeLayerMask;
        target.volumeTrigger = cameraObject.transform;
    }

    void OnReadback(AsyncGPUReadbackRequest request)
    {
        if (request.hasError)
        {
            busy = false;
            return;
        }
        // Copy out now: the readback buffer is only valid during this callback.
        NativeArray<byte> data = request.GetData<byte>();
        byte[] pixels = data.ToArray();
        int quality = Mathf.Clamp(config.videoQuality, 10, 95);
        int width = texture.width;
        int height = texture.height;
        byte mode = (byte)Mode;
        Task.Run(() =>
        {
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                // EncodeArrayToJPG is safe off the main thread.
                byte[] jpg = ImageConversion.EncodeArrayToJPG(pixels, GraphicsFormat.R8G8B8A8_SRGB, (uint)width, (uint)height, 0, quality);
                byte[] frame = new byte[jpg.Length + 2];
                frame[0] = FRAME_KIND_VIDEO;
                frame[1] = mode;
                Buffer.BlockCopy(jpg, 0, frame, 2, jpg.Length);
                // Keep only the newest frame waiting; old video is useless.
                while (encoded.Count > 1 && encoded.TryDequeue(out _))
                {
                }
                encoded.Enqueue(frame);
                lock (statsLock)
                {
                    framesEncoded++;
                    encodeMsTotal += watch.Elapsed.TotalMilliseconds;
                }
            }
            catch
            {
                // A failed frame is just skipped.
            }
            finally
            {
                busy = false;
            }
        });
    }

    public void LogStats(int bytesLastFrame)
    {
        int frames;
        double total;
        lock (statsLock)
        {
            frames = framesEncoded;
            total = encodeMsTotal;
        }
        if (Time.unscaledTime - statsLoggedAt < 10f || frames == 0)
        {
            return;
        }
        Plugin.Log($"Video: {frames / (Time.unscaledTime - statsLoggedAt):0.0} fps sent, encode {total / frames:0.0} ms avg, last frame {bytesLastFrame / 1024f:0.0} KB");
        lock (statsLock)
        {
            framesEncoded = 0;
            encodeMsTotal = 0;
        }
        statsLoggedAt = Time.unscaledTime;
    }

    static Camera GameCamera()
    {
        BaseCamera active = CameraManager.GetActiveCamera();
        if (active != null && active.UnityCamera != null)
        {
            return active.UnityCamera;
        }
        return Camera.main;
    }

    static PlayerBody LocalBody()
    {
        Player local = PlayerRegistry.LocalPlayer;
        return local != null && local.PlayerBody != null && local.IsCharacterSpawned ? local.PlayerBody : null;
    }
}
