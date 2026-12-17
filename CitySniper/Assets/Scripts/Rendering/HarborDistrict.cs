using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Runtime-only visual layer. All positions are in metres in the CitySniper scene.
public sealed class HarborDistrict : MonoBehaviour
{
    readonly Dictionary<string, Mesh> library = new Dictionary<string, Mesh>();
    readonly List<Walker> walkers = new List<Walker>();
    Material paint, closePaint;
    Texture2D swatches, finish, detailMask;
    Transform prop, pack, hand, knife;
    M700ViewModel m700;
    float lastReload;
    WeaponController controls;
    Camera view;
    CharacterController player;
    FirstPersonController movement;
    float phase;
    float stride;
    float runBlend;
    bool lowering;
    Vector3 previousPosition;
    Quaternion previousRotation;
    static readonly Vector3 One = Vector3.one;

    public static void Install(GraphicsQualityManager owner)
    {
        if (!owner.mainCamera || !GameObject.Find("Buildings") || owner.GetComponent<HarborDistrict>()) return;
        var asset = Resources.Load<TextAsset>("Harbor07/District");
        var source = owner.gunRenderer ? owner.gunRenderer.sharedMaterial : null;
        if (!asset || !source)
        {
            Debug.LogWarning("[Harbor07] Missing district resources. Keeping original scene.");
            return;
        }
        var district = owner.gameObject.AddComponent<HarborDistrict>();
        district.Load(asset.bytes, source, owner);
        district.Populate(owner);
    }

    static Texture2D Palette(bool linear) => new Texture2D(8,4,TextureFormat.RGBA32,false,linear)
    {
        filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
    };

    static void DetailSource(Material mat, GraphicsQualityManager owner, string name, float strength)
    {
        foreach (var group in owner.citySurfaces)
        {
            if (!group.textured || group.textured.name != name) continue;
            mat.SetTexture("_DetailAlbedoMap", group.textured.GetTexture("_BaseMap"));
            mat.SetTexture("_DetailNormalMap", group.textured.GetTexture("_BumpMap"));
            mat.SetTextureScale("_DetailAlbedoMap", new Vector2(128,64));
            mat.SetFloat("_DetailAlbedoMapScale", strength);
            mat.SetFloat("_DetailNormalMapScale", strength*.72f);
            mat.EnableKeyword("_DETAIL_SCALED");
            break;
        }
    }

    public void SetDetail(bool enabled)
    {
        foreach (var material in new[]{paint,closePaint})
        {
            if (enabled && material.GetTexture("_DetailNormalMap")) material.EnableKeyword("_DETAIL_SCALED");
            else material.DisableKeyword("_DETAIL_SCALED");
        }
    }

    // 同一个 UV 同时选取色板单元和细节纹理。整数平移保持相邻三角面的纹理连续。
    static void Project(Vector3[] pts, Vector2[] uv, int i, int id, float repeat)
    {
        var n = Vector3.Cross(pts[i+1]-pts[i],pts[i+2]-pts[i]);
        var abs = new Vector3(Mathf.Abs(n.x),Mathf.Abs(n.y),Mathf.Abs(n.z));
        Vector2 Plane(Vector3 p) => abs.y >= Mathf.Max(abs.x,abs.z) ? new Vector2(p.x,p.z) :
            abs.x > abs.z ? new Vector2(p.z,p.y) : new Vector2(p.x,p.y);
        var a = Plane(pts[i]);
        var b = Plane(pts[i+1]);
        var c = Plane(pts[i+2]);
        var min = Vector2.Min(a,Vector2.Min(b,c));
        var max = Vector2.Max(a,Vector2.Max(b,c));
        var span = max-min;
        repeat = Mathf.Min(repeat,13f/Mathf.Max(.001f,Mathf.Max(span.x,span.y)));
        var middle = (min+max)*(.5f*repeat);
        var shift = new Vector2(Mathf.Round(middle.x),Mathf.Round(middle.y));
        for (int j=i;j<i+3;j++)
        {
            var local = (Plane(pts[j])*repeat-shift)/16f;
            uv[j] = new Vector2((id%8+.5f+local.x)/8f,(id/8+.5f+local.y)/4f);
        }
    }

    void Load(byte[] data, Material source, GraphicsQualityManager owner)
    {
        using var reader = new BinaryReader(new MemoryStream(data));
        int count = reader.ReadInt32(), parts = reader.ReadInt32();
        swatches = Palette(false);
        finish = Palette(true);
        detailMask = Palette(true);
        for (int i = 0; i < count; i++)
        {
            int x = i%8, y = i/8;
            bool glass = i is 8 or 10 or 17 or 27 or 28;
            bool alloy = i is 0 or 1 or 2 or 3 or 30;
            bool matte = i is 12 or 13 or 14 or 15 or 19 or 20 or 21;
            swatches.SetPixel(x,y,new Color32(reader.ReadByte(),reader.ReadByte(),reader.ReadByte(),255));
            finish.SetPixel(x,y,new Color(alloy ? .52f : glass ? .05f : .02f,0,0,
                glass ? .97f : alloy ? .49f : matte ? .15f : .31f));
            detailMask.SetPixel(x,y,new Color(1,1,1,glass ? .045f : 1));
        }
        swatches.Apply(false, true);
        finish.Apply(false,true);
        detailMask.Apply(false,true);
        paint = new Material(source) {name = "Harbor 07 / field finish"};
        paint.SetColor("_BaseColor", Color.white);
        paint.SetTexture("_BaseMap", swatches);
        paint.SetTexture("_MetallicGlossMap",finish);
        paint.SetTexture("_DetailMask",detailMask);
        paint.SetFloat("_Smoothness",1f);
        paint.EnableKeyword("_METALLICSPECGLOSSMAP");
        paint.enableInstancing = true;
        closePaint = new Material(paint) {name="Harbor 07 / equipment"};
        DetailSource(paint,owner,"M_Concrete_PBR",.48f);
        DetailSource(closePaint,owner,"M_Metal_PBR",.35f);
        for (int p = 0; p < parts; p++)
        {
            string key = reader.ReadString();
            float repeat = key == "Horizon" ? .06f : key is "Kestrel" or "Tide" or "AmberPack" or "FieldHand" ?
                3.2f : key is "Suit" or "Boot" or "Glove" or "Thigh" or "Sleeve" ? 1.7f : .51f;
            int length = reader.ReadInt32() * 3;
            var vertices = new Vector3[length];
            var uv = new Vector2[length];
            var indices = new int[length];
            for (int i = 0; i < length; i += 3)
            {
                int id = reader.ReadByte();
                for (int j = i; j < i + 3; j++)
                {
                    vertices[j] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    indices[j] = j;
                }
                Project(vertices,uv,i,id,repeat);
            }
            var mesh = new Mesh { name = key, vertices = vertices, uv = uv, triangles = indices };
            mesh.RecalculateNormals();
            if (key is "Cypress" or "DistantCypress" or "Horizon" or "Suit" or "Sleeve" or "Thigh" or "Glove" or "Boot" or "FieldHand")
            {
                // 顶点因色板 UV 而分离。只平滑曲面，保留建筑和硬边附件的折线。
                var normals = mesh.normals;
                var sums = new Dictionary<Vector3,Vector3>();
                foreach (var index in indices)
                {
                    var position = vertices[index];
                    sums.TryGetValue(position,out Vector3 sum);
                    sums[position] = sum + normals[index];
                }
                foreach (var index in indices)
                {
                    var average = sums[vertices[index]].normalized;
                    if (Vector3.Dot(normals[index],average) > .72f)
                        normals[index] = average;
                }
                mesh.normals = normals;
            }
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            bool actor = key == "Suit" || key == "Sleeve" || key == "Glove" || key == "Thigh" || key == "Boot";
            mesh.UploadMeshData(!actor);
            library.Add(key, mesh);
        }
    }

    Transform Part(string key, Transform parent, Vector3 local)
    {
        var go = new GameObject(key);
        var t = go.transform;
        t.SetParent(parent, false);
        t.localPosition = local;
        go.AddComponent<MeshFilter>().sharedMesh = library[key];
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = key is "Kestrel" or "Tide" or "AmberPack" or "FieldHand" ? closePaint : paint;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.BlendProbesAndSkybox;
        renderer.receiveGI = ReceiveGI.LightProbes;
        return t;
    }

    void Populate(GraphicsQualityManager owner)
    {
        view = owner.mainCamera;
        player = view.GetComponentInParent<CharacterController>();
        var block = new GameObject("Harbor 07").transform;
        block.SetParent(transform, false);
        Part("Street", block, Vector3.zero);
        Part("Horizon", block, Vector3.zero);
        foreach (Transform tower in GameObject.Find("Buildings").transform)
        {
            if (tower.name != "Building") continue;
            Vector3 origin = tower.position;
            origin.y = 0;
            float height = tower.lossyScale.y;
            int levels = Mathf.Max(2, Mathf.RoundToInt(height / 3.35f));
            var facade = new GameObject("Facade").transform;
            facade.SetParent(block, false);
            facade.position = origin;
            for (int i = 0; i < levels; i++)
                Part("Floor", facade, Vector3.up * (height * i / levels)).localScale =
                    new Vector3(1, height / (3 * levels), 1);
            Part("Lobby", facade, Vector3.zero);
            Part("Roof", facade, Vector3.up * (height + .4f));
        }
        Container(-11, 10, false);
        Container(13, 15, true);
        Container(15.7f, 15, false);
        Container(12.9f, -12, false);
        Container(-11, -30, true);
        Container(11, 44, true);
        Container(-19, 22, true);
        Container(22, 11, false);
        void Container(float x, float z, bool blue)
        {
            var t = Part(blue ? "Cargo" : "Freight", block, new Vector3(x, 0, z));
            var box = t.gameObject.AddComponent<BoxCollider>();
            box.center = Vector3.up * 1.25f;
            box.size = new Vector3(2.58f, 2.5f, 6.14f);
        }
        for (int s = -1; s <= 1; s += 2)
            for (int i = 0; i < 24; i++)
            {
                float z = -72 + 6 * i;
                if (Mathf.Abs(z) < 9) continue;
                var tree = Part("DistantCypress", block, new Vector3(s * (26 + i % 4), 0, z));
                tree.localRotation = Quaternion.Euler(0,i*137f,0);
                tree.localScale = One * (.82f + .14f * (i % 5));
            }
        foreach (var p in new[] { new Vector3(-8.7f, 0, 13.5f), new Vector3(9.2f, 0, 11),
            new Vector3(9.8f, 0, 26), new Vector3(-9, 0, 27), new Vector3(-12, 0, -15) })
            Part("Cypress", block, p).localScale = One * .87f;
        foreach (var agent in FindObjectsByType<EnemyAI>())
        {
            var body = Part("Suit", agent.transform, Vector3.zero);
            var scale = agent.transform.lossyScale;
            float ratio = agent.GetComponent<CharacterController>().height * scale.y / 1.84f;
            body.localScale = new Vector3(ratio / scale.x, ratio / scale.y, ratio / scale.z);
            walkers.Add(new Walker(this, body, agent.GetComponent<CharacterController>()));
            agent.GetComponent<MeshRenderer>().enabled = false;
        }
        prop = Part("Kestrel", view.transform, new Vector3(.207f, -.261f, .163f));
        controls = owner.gunRenderer.GetComponent<WeaponController>();
        foreach (var enemy in FindObjectsByType<EnemyHealth>())
            controls.RegisterVisual(enemy);
        pack = Part("AmberPack", prop, Vector3.zero);
        hand = Part("FieldHand", prop, Vector3.zero);
        m700 = M700ViewModel.TryInstall(prop, pack, closePaint, owner);
        knife = Part("Tide", view.transform, Vector3.zero);
        knife.gameObject.layer = ScopeDisplay.ViewModelLayer;
        knife.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        knife.gameObject.SetActive(false);
        foreach (var piece in prop.GetComponentsInChildren<Renderer>())
        {
            piece.gameObject.layer = ScopeDisplay.ViewModelLayer;
            piece.shadowCastingMode = ShadowCastingMode.Off;
        }
        owner.gunRenderer.enabled = false;
        if (player && player.transform.Find("Body") is Transform shell)
        {
            movement = player.GetComponent<FirstPersonController>();
            shell.GetComponent<Renderer>().enabled = false;
            var avatar = Part("Suit", player.transform, Vector3.zero);
            walkers.Add(new Walker(this, avatar, player, movement));
            foreach (var part in avatar.GetComponentsInChildren<Renderer>())
                part.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }
        RenderSettings.fogDensity = .0082f;
        RenderSettings.fogColor = new Color(.68f,.715f,.735f);
        RenderSettings.ambientSkyColor = new Color(.53f,.61f,.7f);
        RenderSettings.ambientEquatorColor = new Color(.41f,.43f,.44f);
        RenderSettings.ambientGroundColor = new Color(.28f,.255f,.22f);
        var sun = GameObject.Find("Sun (Directional Light)")?.GetComponent<Light>();
        if (sun)
        {
            RenderSettings.sun = sun;
            sun.transform.rotation = Quaternion.Euler(31,-48,0);
            sun.color = new Color(1,.944f,.854f);
            sun.intensity = 1.72f;
            sun.shadowStrength = .88f;
        }
        if (owner.postProcessVolume && owner.postProcessVolume.profile.TryGet(out ColorAdjustments grade))
        {
            grade.contrast.Override(7);
            grade.saturation.Override(-8);
        }
        Debug.Log($"[Harbor07] Loaded {library.Count} shared models and {walkers.Count} characters.");
    }

    void LateUpdate()
    {
        foreach (var walker in walkers) walker.Tick();
        if (!prop || !view) return;
        float speed = player ? Vector3.ProjectOnPlane(player.velocity, Vector3.up).magnitude : 0;
        float gait = player && player.isGrounded ? Mathf.Clamp01(speed / 5f) : 0;
        stride = Mathf.MoveTowards(stride, gait, Time.deltaTime * 5f);
        runBlend = Mathf.MoveTowards(runBlend, movement && movement.IsRunning ? gait : 0, Time.deltaTime * 5f);
        float crawl = movement ? movement.Crawl : 0;
        phase += speed * Time.deltaTime * Mathf.Lerp(2.35f, 4.4f, crawl);
        var display = controls ? controls.Display : null;
        if (display) display.Track(prop);
        float zoom = display ? display.Blend : 0;
        bool melee = controls.KnifeEquipped;
        if (knife.gameObject.activeSelf != melee)
        {
            knife.gameObject.SetActive(melee);
            prop.gameObject.SetActive(!melee);
            lastReload = 0;
        }
        var current = melee ? knife : prop;
        if (controls.Stowing)
        {
            // 从当前画面收起，避免打断开镜、挥动或换弹时模型先跳回默认姿势。
            if (!lowering)
            {
                previousPosition = current.localPosition;
                previousRotation = current.localRotation;
                lowering = true;
            }
            float tOut = controls.StowBlend;
            current.localPosition = previousPosition + new Vector3(melee ? .16f : .10f, -.82f, -.045f) * tOut;
            current.localRotation = previousRotation * Quaternion.Euler(33*tOut, 12*tOut, (melee ? -42 : -28)*tOut);
            return;
        }
        lowering = false;
        if (melee)
        {
            float t = controls.Swing;
            float slash = Mathf.SmoothStep(0,1,(t-.13f)/.32f) - Mathf.SmoothStep(0,1,(t-.48f)/.52f);
            float lift = Mathf.Sin(t*Mathf.PI);
            knife.localPosition = new Vector3(.225f-.39f*slash+.009f*stride*Mathf.Sin(phase),
                -.196f+.1f*lift-.099f*slash+.006f*stride*Mathf.Cos(2*phase),.44f+.12f*lift);
            knife.localRotation = Quaternion.Euler(24+24*slash, -18, 21+54*slash);
            AnimateEquip(knife, true, runBlend*(1-lift));
            return;
        }
        var relaxed = new Vector3(.207f + .007f * stride * Mathf.Sin(phase),
            -.261f + .004f * stride * Mathf.Sin(2 * phase) + .0013f * Mathf.Sin(Time.time * 2), .163f);
        relaxed.x -= crawl * (.025f + stride * .06f * Mathf.Sin(phase));
        relaxed.y -= crawl * (.018f + stride * .035f * Mathf.Cos(2 * phase));
        // 按短边控制圆角窗口的画面占比。
        float eyeGap = ScopeDisplay.EndDistance(view);
        // 先移入视野中央，再平顺靠近相机，镜面投影与模型同步。
        float align = zoom * (2 - zoom);
        float pull = Mathf.SmoothStep(0,1,(zoom-.12f)/.88f);
        float arc = 4 * zoom * (1-zoom);
        float kick = display ? display.Kick : 0;
        prop.localPosition = new Vector3(relaxed.x * (1-align), Mathf.Lerp(relaxed.y, -.135f, align) + .017f*arc,
            Mathf.Lerp(relaxed.z, eyeGap - ScopeDisplay.RimDepth, pull) - .032f*kick);
        prop.localRotation = Quaternion.Slerp(Quaternion.Euler(-3, -7, -3 + stride * Mathf.Sin(phase) * .7f),
            Quaternion.identity, align) * Quaternion.Euler(-kick * Mathf.Lerp(4f,1.2f,zoom),0,-5*arc+.6f*kick);
        AnimatePack(controls.Ammo.Progress, display);
        AnimateEquip(prop, false, runBlend*(1-zoom)*(controls.Ammo.Reloading ? 0 : 1));
    }

    void AnimateEquip(Transform item, bool melee, float running)
    {
        float t = controls.DrawBlend;
        float drop = 1-Mathf.SmoothStep(0,1,t/.81f);
        float arc = 4*drop*(1-drop);
        float settle = Mathf.SmoothStep(0,1,(t-.50f)/.26f) - Mathf.SmoothStep(0,1,(t-.76f)/.24f);
        float sway = running * Mathf.Sin(phase);
        item.localPosition += new Vector3(
            (melee ? .13f : .075f)*drop - .036f*arc + .012f*sway,
            -.72f*drop + .014f*settle - .036f*running,
            -.035f*drop + .047f*arc);
        item.localRotation *= Quaternion.Euler(24*drop - 2*settle + 4*running,
            15*arc - 8*running, (melee ? -55 : -26)*drop + 3*settle + 2*sway);
    }

    void AnimatePack(float t, ScopeDisplay display)
    {
        float Ease(float a, float b) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
        float tilt = Ease(0,.26f) - Ease(.77f,1);
        float reach = Ease(.10f,.29f) - Ease(.73f,.92f);
        float dip = Ease(.29f,.48f) - Ease(.53f,.73f);
        float sweep = Mathf.Sin(Mathf.PI * Ease(.30f,.72f));
        float settle = Ease(.70f,.74f)-Ease(.74f,.8f);
        prop.localPosition += new Vector3(-.027f,.132f,.075f) * tilt + Vector3.up * .012f * settle;
        prop.localRotation *= Quaternion.Euler(-6*tilt,12*tilt,-49*tilt);

        var travel = new Vector3(.17f*dip, -.52f*dip, -.075f*sweep);
        pack.localPosition = new Vector3(0,-.068f,.386f) + travel;
        pack.localRotation = Quaternion.Euler(-15*sweep, 25*dip, 14*dip);
        if (m700 && m700.Ready) m700.AnimateReload(t);
        hand.localPosition = new Vector3(-.01f,-.096f,-.171f)*reach + travel;
        if (display && ((lastReload < .29f && t >= .29f) || (lastReload < .73f && t >= .73f)))
            display.PackCue(t >= .73f);
        lastReload = t;
    }

    sealed class Walker
    {
        readonly CharacterController motor;
        readonly FirstPersonController local;
        readonly Transform torso;
        readonly Transform[] arms = new Transform[2], legs = new Transform[2], knees = new Transform[2];
        float cycle, weight;

        public Walker(HarborDistrict district, Transform body, CharacterController controller,
            FirstPersonController playerMotion = null)
        {
            torso = body;
            motor = controller;
            local = playerMotion;
            cycle = body.position.z;
            for (int i = 0; i < 2; i++)
            {
                int side = 2 * i - 1;
                arms[i] = district.Part("Sleeve", body, new Vector3(side * .237f, .471f, 0));
                var forearm = district.Part("Glove", arms[i], new Vector3(0, -.298f, 0));
                forearm.localRotation = Quaternion.Euler(-62, -side * 14, 0);
                legs[i] = district.Part("Thigh", body, new Vector3(side * .105f, -.064f, 0));
                knees[i] = district.Part("Boot", legs[i], new Vector3(0, -.415f, 0));
            }
        }

        public void Tick()
        {
            if (!motor || !torso) return;
            float speed = Vector3.ProjectOnPlane(motor.velocity, Vector3.up).magnitude;
            weight = Mathf.MoveTowards(weight, Mathf.Clamp01(speed / 2.4f), Time.deltaTime * 7);
            cycle += speed * Time.deltaTime * 4.2f;
            float crouch = local ? local.Low : 0;
            float prone = local ? local.Crawl : 0;
            float bend = 25 * crouch + 59 * prone;
            float bob = (.018f - .028f * Mathf.Cos(2 * cycle)) * weight;
            torso.localPosition = new Vector3(0, bob * (1-prone) - .47f * crouch - .17f * prone,
                -.12f * crouch - .25f * prone);
            torso.localRotation = Quaternion.Euler(bend, 0, 0);
            for (int i = 0; i < 2; i++)
            {
                float t = cycle + i * Mathf.PI;
                float swing = weight * Mathf.Sin(t);
                float hip = Mathf.Lerp(-5 - 30 * swing, -66 - 13 * swing, crouch);
                float knee = Mathf.Lerp(9 + weight * 48 * Mathf.Max(0, Mathf.Cos(t)), 126 + 11 * swing, crouch);
                legs[i].localRotation = Quaternion.Euler(Mathf.Lerp(hip, 85 - 8 * swing, prone) - bend,
                    prone * (2 * i - 1) * 13, 0);
                knees[i].localRotation = Quaternion.Euler(Mathf.Lerp(knee, 16 + 12 * swing, prone), 0, 0);
                float elbow = local ? -27 + swing * 10 : 14 + 23 * swing;
                arms[i].localRotation = Quaternion.Euler(Mathf.Lerp(elbow, -49 + 19 * swing, prone) - bend,
                    0, (2 * i - 1) * (7 + 17 * prone));
            }
        }
    }

    void OnDestroy()
    {
        foreach (var mesh in library.Values) Destroy(mesh);
        if (paint) Destroy(paint);
        if (closePaint) Destroy(closePaint);
        if (finish) Destroy(finish);
        if (detailMask) Destroy(detailMask);
        if (swatches) Destroy(swatches);
    }
}
