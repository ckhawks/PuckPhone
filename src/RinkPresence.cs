using System.Collections.Generic;
using UnityEngine;

namespace PuckPhone;

// What other PuckPhone players on your server are doing with their phones, shown in the rink:
// a phone held in front of them while it is out, three bouncing dots over their head while
// they type, and a ringtone from their spot on the ice while they are being called. States
// arrive from the relay; players without the mod show nothing.
public class RinkPresence
{
    public struct State
    {
        public bool Open;
        public bool Ringing;
        public bool Typing;
        public bool Call;

        public bool Any => Open || Ringing || Typing || Call;
    }

    class Props
    {
        public GameObject Root;
        public GameObject Phone;
        public GameObject Dots;
        public Transform[] DotParts;
        public AudioSource Ring;
    }

    readonly Dictionary<string, State> states = new Dictionary<string, State>();
    readonly Dictionary<string, Props> props = new Dictionary<string, Props>();
    readonly AudioClip ringtone;
    // Do Not Disturb, or ring volume off: other people's phones ring silently for you too.
    public bool Quiet;
    Material phoneBody;
    Material phoneScreen;
    Material dotMaterial;

    public RinkPresence(AudioClip ringtone)
    {
        this.ringtone = ringtone;
    }

    public void Set(string steamId, State state)
    {
        if (state.Any)
        {
            states[steamId] = state;
        }
        else
        {
            states.Remove(steamId);
        }
    }

    public void Clear()
    {
        states.Clear();
        foreach (Props p in props.Values)
        {
            Object.Destroy(p.Root);
        }
        props.Clear();
    }

    // Main thread, every frame.
    public void Tick()
    {
        // Drop props for players who stopped, left, or whose character is gone.
        List<string> stale = null;
        foreach (KeyValuePair<string, Props> pair in props)
        {
            if (!states.ContainsKey(pair.Key) || FindBody(pair.Key) == null)
            {
                (stale ??= new List<string>()).Add(pair.Key);
            }
        }
        if (stale != null)
        {
            foreach (string id in stale)
            {
                Object.Destroy(props[id].Root);
                props.Remove(id);
            }
        }

        foreach (KeyValuePair<string, State> pair in states)
        {
            PlayerBody body = FindBody(pair.Key);
            if (body == null)
            {
                continue;
            }
            if (!props.TryGetValue(pair.Key, out Props p) || p.Root == null)
            {
                p = Create();
                props[pair.Key] = p;
            }
            Place(p, body, pair.Value);
        }
    }

    static PlayerBody FindBody(string steamId)
    {
        Player player = PlayerRegistry.GetPlayerBySteamId(steamId);
        if (player == null || player.IsLocalPlayer || !player.IsCharacterSpawned || player.PlayerBody == null)
        {
            return null;
        }
        return player.PlayerBody;
    }

    void Place(Props p, PlayerBody body, State state)
    {
        Transform head = body.PlayerMesh != null && body.PlayerMesh.PlayerHead != null ? body.PlayerMesh.PlayerHead.transform : body.transform;
        Vector3 forward = Vector3.ProjectOnPlane(body.transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f)
        {
            forward = Vector3.forward;
        }
        Vector3 right = Vector3.Cross(Vector3.up, forward);

        // Held out in front of the chest, tilted toward the face, like reading it.
        bool holding = state.Open || state.Typing || state.Call;
        p.Phone.SetActive(holding);
        if (holding)
        {
            Vector3 at = head.position - Vector3.up * 0.28f + forward * 0.32f + right * 0.05f;
            p.Phone.transform.position = at;
            p.Phone.transform.rotation = Quaternion.LookRotation(head.position - at, Vector3.up) * Quaternion.Euler(0, 180f, 0);
        }

        p.Dots.SetActive(state.Typing);
        if (state.Typing)
        {
            p.Dots.transform.position = head.position + Vector3.up * 0.42f;
            Camera view = Camera.main;
            if (view != null)
            {
                p.Dots.transform.rotation = Quaternion.LookRotation(p.Dots.transform.position - view.transform.position, Vector3.up);
            }
            float t = Time.time * 6f;
            for (int i = 0; i < p.DotParts.Length; i++)
            {
                float wave = Mathf.Max(0f, Mathf.Sin(t - i * 0.9f));
                p.DotParts[i].localPosition = new Vector3((i - 1) * 0.09f, wave * 0.05f, 0f);
            }
        }

        p.Root.transform.position = head.position;
        p.Ring.mute = Quiet;
        if (state.Ringing && !p.Ring.isPlaying)
        {
            p.Ring.Play();
        }
        else if (!state.Ringing && p.Ring.isPlaying)
        {
            p.Ring.Stop();
        }
    }

    Props Create()
    {
        EnsureMaterials();
        GameObject root = new GameObject("PuckPhoneRinkProps");

        GameObject phone = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.Destroy(phone.GetComponent<Collider>());
        phone.name = "Phone";
        phone.transform.SetParent(root.transform, false);
        phone.transform.localScale = new Vector3(0.075f, 0.15f, 0.012f);
        phone.GetComponent<MeshRenderer>().sharedMaterial = phoneBody;
        GameObject screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.Destroy(screen.GetComponent<Collider>());
        screen.transform.SetParent(phone.transform, false);
        screen.transform.localPosition = new Vector3(0, 0, -0.51f);
        screen.transform.localScale = new Vector3(0.88f, 0.9f, 1f);
        screen.GetComponent<MeshRenderer>().sharedMaterial = phoneScreen;

        GameObject dots = new GameObject("Typing");
        dots.transform.SetParent(root.transform, false);
        Transform[] parts = new Transform[3];
        for (int i = 0; i < 3; i++)
        {
            GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(dot.GetComponent<Collider>());
            dot.transform.SetParent(dots.transform, false);
            dot.transform.localScale = Vector3.one * 0.06f;
            dot.GetComponent<MeshRenderer>().sharedMaterial = dotMaterial;
            parts[i] = dot.transform;
        }

        AudioSource ring = root.AddComponent<AudioSource>();
        ring.clip = ringtone;
        ring.loop = true;
        ring.spatialBlend = 1f;
        ring.rolloffMode = AudioRolloffMode.Linear;
        ring.minDistance = 2f;
        ring.maxDistance = 25f;
        ring.volume = 0.8f;

        return new Props { Root = root, Phone = phone, Dots = dots, DotParts = parts, Ring = ring };
    }

    void EnsureMaterials()
    {
        if (phoneBody != null)
        {
            return;
        }
        // The game runs URP; the built-in primitive material would render pink.
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? lit;
        phoneBody = Make(lit, new Color(0.06f, 0.06f, 0.08f, 1f));
        phoneScreen = Make(unlit, new Color(0.35f, 0.65f, 1f, 1f));
        dotMaterial = Make(unlit, Color.white);
    }

    static Material Make(Shader shader, Color color)
    {
        Material m = new Material(shader);
        m.color = color;
        if (m.HasProperty("_BaseColor"))
        {
            m.SetColor("_BaseColor", color);
        }
        return m;
    }
}
