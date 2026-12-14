using UnityEngine;

// 主相机统一变焦，圆角窗口保持镂空。
public sealed class ScopeDisplay : MonoBehaviour
{
    public const int ViewModelLayer = 2;
    public const float RimDepth = .32f;
    Camera source;
    float baseFov, progress;
    Transform model;
    float fired = -100, contact = -100, landed = -100;
    Vector3 traceStart, traceEnd, impact;
    string label;
    Color accent;
    GUIStyle feedback;
    AudioSource audioOut;
    AudioClip pulseSound, hitSound, clickSound;
    public float Blend => Mathf.SmoothStep(0, 1, progress);
    public bool Visible => progress > .45f;
    public float Kick
    {
        get
        {
            float age = Time.time - fired;
            return Mathf.SmoothStep(0, 1, age / .043f) * (1 - Mathf.SmoothStep(0, 1, (age - .043f) / .21f));
        }
    }
    public void Track(Transform visual) => model = visual;
    public void Initialize(Camera main)
    {
        source = main;
        baseFov = main.fieldOfView;
        audioOut = gameObject.AddComponent<AudioSource>();
        audioOut.playOnAwake = false;
        audioOut.spatialBlend = 0;
        pulseSound = Cue(false);
        hitSound = Cue(true);
        var samples = new float[3600];
        var random = new System.Random(90);
        for (int i=0; i<samples.Length; i++)
        {
            float t = i / 44100f;
            samples[i] = (.3f*Mathf.Sin(2400*t) + (float)random.NextDouble()-.5f)*Mathf.Exp(-66*t);
        }
        clickSound = AudioClip.Create("Pack",samples.Length,1,44100,false);
        clickSound.SetData(samples,0);
    }

    public void PackCue(bool seated) => audioOut.PlayOneShot(clickSound,seated ? .76f : .42f);

    // 本地合成两段短音效，不依赖额外音频资源。
    static AudioClip Cue(bool hit)
    {
        const int rate = 44100;
        var samples = new float[hit ? 3969 : 13230];
        var rng = new System.Random(72);
        float low = 0;
        for (int i=0; i<samples.Length; i++)
        {
            float t = i / (float)rate;
            float noise = (float)rng.NextDouble()*2-1;
            low += (noise-low)*.22f;
            samples[i] = hit
                ? .23f * Mathf.Sin(t*6450) * Mathf.Exp(-60*t)
                : .38f * Mathf.Sin(t*(860-1500*t)) * Mathf.Exp(-24*t)
                    + .7f * low * Mathf.Exp(-19*t) + .34f * noise * Mathf.Exp(-140*t);
        }
        var clip = AudioClip.Create(hit ? "Contact" : "Pulse", samples.Length, 1, rate, false);
        clip.SetData(samples,0);
        return clip;
    }

    void OnDestroy()
    {
        if (pulseSound) Destroy(pulseSound);
        if (clickSound) Destroy(clickSound);
        if (hitSound) Destroy(hitSound);
    }

    public static float EndDistance(Camera view) =>
        .033f / (.25f * Mathf.Min(1, view.aspect) * Mathf.Tan(.5f * view.fieldOfView * Mathf.Deg2Rad));

    public void Tick(bool open, float magnification, float speed)
    {
        if (!source) return;
        float duration = (open ? .31f : .24f) * 12 / Mathf.Max(1, speed);
        progress = Mathf.MoveTowards(progress, open ? 1 : 0, Time.deltaTime / duration);
        float zoom = Mathf.Lerp(1, magnification, Mathf.SmoothStep(0, 1, (progress - .1f) / .9f));
        source.fieldOfView = 2 * Mathf.Atan(Mathf.Tan(baseFov * .5f * Mathf.Deg2Rad) / zoom) * Mathf.Rad2Deg;
    }

    public void Hide()
    {
        progress = 0;
        if (source) source.fieldOfView = baseFov;
    }

    void OnDisable() => Hide();

    public void Pulse()
    {
        fired = Time.time;
        audioOut.PlayOneShot(pulseSound,.65f);
        traceStart = traceEnd = Vector3.zero;
    }

    public void Trail(Vector3 from, Vector3 to)
    {
        traceStart = from;
        traceEnd = to;
        contact = Time.time;
    }

    public void Impact(Vector3 point, string text, bool critical)
    {
        landed = Time.time;
        impact = point;
        label = text;
        if (text != null) audioOut.PlayOneShot(hitSound,.55f);
        accent = critical ? new Color(1, .64f, .2f) : Color.white;
    }

    static void Dot(Vector2 p, float r, Color tint)
    {
        GUI.DrawTexture(new Rect(p.x-r, p.y-r, r*2, r*2), Texture2D.whiteTexture,
            ScaleMode.StretchToFill, true, 1, tint, 0, r);
    }

    static void Stroke(Vector2 a, Vector2 b, float width, Color color)
    {
        Vector2 d = b-a;
        if (d.sqrMagnitude < .01f) return;
        var matrix = GUI.matrix;
        GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y,d.x) * Mathf.Rad2Deg, a);
        GUI.DrawTexture(new Rect(a.x, a.y-width*.5f, d.magnitude, width), Texture2D.whiteTexture,
            ScaleMode.StretchToFill, true, 0, color, 0, 0);
        GUI.matrix = matrix;
    }

    bool ScreenPoint(Vector3 world, out Vector2 p)
    {
        Vector3 v = source.WorldToScreenPoint(world);
        p = new Vector2(v.x, Screen.height-v.y);
        return v.z > source.nearClipPlane;
    }

    public void Draw()
    {
        if (!source || Event.current.type != EventType.Repaint) return;
        Vector2 center = new Vector2(Screen.width,Screen.height) * .5f;
        if (Visible)
        {
            Vector2 dot = center;
            if (model && ScreenPoint(model.TransformPoint(0,.135f,RimDepth),out var ring))
                dot = Vector2.Lerp(ring,center,Mathf.SmoothStep(0,1,(progress-.55f)/.32f));
            float r = Mathf.Max(1.8f,Screen.height*.0024f);
            float alpha = Mathf.SmoothStep(0,1,(progress-.45f)/.4f);
            Dot(dot,r*2.4f,new Color(1,.02f,0,.18f*alpha));
            Dot(dot,r,new Color(1,.035f,.02f,alpha));
        }
        float fade = 1-(Time.time-contact)/.065f;
        if (fade>0 && ScreenPoint(traceStart,out var a) && ScreenPoint(traceEnd,out var b))
            Stroke(a,b,1.6f,new Color(1,.79f,.4f,.7f*fade));
        float age = Time.time-landed;
        if (age<.14f && ScreenPoint(impact,out var spot))
        {
            for(int i=0;i<7;i++)
            {
                var dir = new Vector2(Mathf.Cos(i*2.7f),Mathf.Sin(i*2.7f));
                var p = spot + dir * (3+age*(80+18*i));
                Stroke(p,p+dir*4,1.6f,new Color(1,.78f,.42f,1-age/.14f));
            }
        }
        if (label == null || age >= .67f) return;
        if (age < .21f)
            for(int i=0;i<4;i++)
            {
                var d = new Vector2(i%2==0 ? 1 : -1, i<2 ? 1 : -1);
                Stroke(center+d*6,center+d*12,2,accent);
            }
        feedback ??= new GUIStyle(GUI.skin.label) {fontSize=15,fontStyle=FontStyle.Bold};
        var rect = new Rect(center.x+22,center.y-32-age*26,285,26);
        float opacity = Mathf.Clamp01((.67f-age)*5);
        feedback.normal.textColor = new Color(0,0,0,opacity);
        GUI.Label(rect,label,feedback);
        rect.position -= Vector2.one;
        feedback.normal.textColor = new Color(accent.r,accent.g,accent.b,opacity);
        GUI.Label(rect,label,feedback);
    }
}
