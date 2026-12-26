using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PuckPhone;

// The camera for stories: a live viewfinder and a one-shot JPEG snapshot. Its own camera and
// texture, separate from FaceTime's VideoCapture, rendered with one-off render requests.
public sealed class StoryCamera : IDisposable
{
    public const int WIDTH = 360;
    public const int HEIGHT = 480;
    // Kept under this so a story upload stays small; quality steps down until it fits.
    public const int MAX_BYTES = 60 * 1024;

    public bool Selfie = true;
    public RenderTexture Preview => texture;

    GameObject cameraObject;
    Camera camera;
    RenderTexture texture;
    bool failed;

    void Ensure()
    {
        if (camera != null)
        {
            return;
        }
        cameraObject = new GameObject("PuckPhoneStoryCamera");
        UnityEngine.Object.DontDestroyOnLoad(cameraObject);
        camera = cameraObject.AddComponent<Camera>();
        camera.enabled = false;
        texture = new RenderTexture(WIDTH, HEIGHT, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        texture.name = "PuckPhoneStoryCamera";
        texture.Create();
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
        cameraObject = null;
        camera = null;
        texture = null;
    }

    // Renders one frame into Preview. False when there is nothing to film.
    public bool Render()
    {
        if (failed)
        {
            return false;
        }
        BaseCamera active = CameraManager.GetActiveCamera();
        Camera game = active != null && active.UnityCamera != null ? active.UnityCamera : Camera.main;
        if (game == null)
        {
            return false;
        }
        Ensure();
        camera.CopyFrom(game);
        camera.enabled = false;
        camera.targetTexture = texture;
        camera.nearClipPlane = 0.05f;
        UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
        UniversalAdditionalCameraData source = game.GetComponent<UniversalAdditionalCameraData>();
        if (data != null && source != null)
        {
            data.renderType = CameraRenderType.Base;
            data.renderPostProcessing = source.renderPostProcessing;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            data.volumeLayerMask = source.volumeLayerMask;
            data.volumeTrigger = cameraObject.transform;
        }

        Player local = PlayerRegistry.LocalPlayer;
        PlayerBody body = local != null && local.IsCharacterSpawned ? local.PlayerBody : null;
        Transform head = body != null && body.PlayerMesh != null && body.PlayerMesh.PlayerHead != null ? body.PlayerMesh.PlayerHead.transform : null;
        bool[] restore = null;
        MeshRendererHider hider = null;
        if (head != null && Selfie)
        {
            PlaceSelfie(body, head, game.transform);
            // First person hides your own body from the game camera; the selfie needs it.
            hider = body.MeshRendererHider;
            restore = ShowBody(hider);
        }
        else if (head != null)
        {
            // Held up in front of the chest, pointing where you look.
            Vector3 flat = Vector3.ProjectOnPlane(game.transform.forward, Vector3.up).normalized;
            cameraObject.transform.SetPositionAndRotation(head.position - Vector3.up * 0.3f + flat * 0.35f, Quaternion.LookRotation(game.transform.forward, Vector3.up));
            camera.fieldOfView = 70f;
        }
        else
        {
            // Menus or spectating: what the player sees.
            cameraObject.transform.SetPositionAndRotation(game.transform.position, game.transform.rotation);
            camera.fieldOfView = game.fieldOfView;
        }

        try
        {
            RenderPipeline.StandardRequest request = new RenderPipeline.StandardRequest { destination = texture };
            if (!RenderPipeline.SupportsRenderRequest(camera, request))
            {
                failed = true;
                Plugin.LogError("This render pipeline does not support render requests; the story camera is off.");
                return false;
            }
            RenderPipeline.SubmitRenderRequest(camera, request);
            return true;
        }
        catch (Exception e)
        {
            failed = true;
            Plugin.LogError($"Story camera render failed: {e.Message}");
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
    }

    // Renders a fresh frame and reads it back. Returns the JPEG (or null) and the still to show.
    public byte[] Snap(out Texture2D still)
    {
        still = null;
        if (!Render())
        {
            return null;
        }
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = texture;
        still = new Texture2D(WIDTH, HEIGHT, TextureFormat.RGB24, false);
        still.ReadPixels(new Rect(0, 0, WIDTH, HEIGHT), 0, 0);
        still.Apply();
        RenderTexture.active = previous;
        return Encode(still);
    }

    // A saved photo at story size (its shape kept, never enlarged). Returns the JPEG (or null)
    // and the still to show.
    public static byte[] Shrink(Texture photo, out Texture2D still)
    {
        (int width, int height) = PhotoMath.FitInside(photo.width, photo.height, WIDTH, HEIGHT);
        RenderTexture previous = RenderTexture.active;
        RenderTexture small = null;
        Texture source = photo;
        int w = photo.width;
        int h = photo.height;
        // Halved step by step: one big jump would skip pixels and look jagged.
        do
        {
            w = Mathf.Max(width, w / 2);
            h = Mathf.Max(height, h / 2);
            RenderTexture next = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            next.filterMode = FilterMode.Bilinear;
            Graphics.Blit(source, next);
            if (small != null)
            {
                RenderTexture.ReleaseTemporary(small);
            }
            small = next;
            source = next;
        }
        while (w > width || h > height);
        RenderTexture.active = small;
        still = new Texture2D(width, height, TextureFormat.RGB24, false);
        still.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        still.Apply();
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(small);
        return Encode(still);
    }

    static byte[] Encode(Texture2D still)
    {
        byte[] jpeg = null;
        foreach (int quality in new[] { 70, 60, 50, 40, 30 })
        {
            jpeg = still.EncodeToJPG(quality);
            if (jpeg.Length <= MAX_BYTES)
            {
                break;
            }
        }
        return jpeg != null && jpeg.Length <= MAX_BYTES ? jpeg : null;
    }

    // At arm's length in front of the face, a little to the side, looking back at the head.
    void PlaceSelfie(PlayerBody body, Transform head, Transform game)
    {
        Vector3 forward = Vector3.ProjectOnPlane(game.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f)
        {
            forward = Vector3.ProjectOnPlane(body.transform.forward, Vector3.up);
        }
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 target = head.position;
        cameraObject.transform.position = target + forward * 1.1f + right * 0.18f + Vector3.up * 0.12f;
        cameraObject.transform.LookAt(target);
        camera.fieldOfView = 60f;
    }

    static bool[] ShowBody(MeshRendererHider hider)
    {
        if (hider == null || hider.meshRenderers == null)
        {
            return null;
        }
        bool[] was = new bool[hider.meshRenderers.Count];
        for (int i = 0; i < was.Length; i++)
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
}
