using MelonLoader;
using UnityEngine;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.Persistence;
using Il2CppScheduleOne.PlayerScripts;
using S1API.Items.Storable;
using GameInput = Il2CppScheduleOne.GameInput;
using Registry = Il2CppScheduleOne.Registry;

[assembly: MelonInfo(typeof(Drip.Mod), "Drip", "0.3.4", "DooDesch")]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace Drip;

public sealed partial class Mod : MelonMod
{
    const string Id = "dripcan";
    const string SpongeId = "dripsponge";
    bool spongeHeld;
    bool main, registered, failed, held, spraying;
    bool waitForRelease;
    Paint paint;
    float hue = .96f, saturation = .9f, value = 1, pressure = .8f;
    Color Ink => Color.HSVToRGB(hue,saturation,value);
    int cap = 1;
    readonly string[] caps = { "Liner", "Classic", "Fat" };
    readonly float[] widths = { .012f,.038f,.092f };
    float Radius(float distance) => widths[cap]*(.36f+distance*.78f);
    RaycastHit previous;
    readonly System.Random random = new();
    readonly List<Run> runs = new();

    sealed class Run
    {
        public Guid Owner;
        public float Travel;
        public RaycastHit Hit;
        public float Width, Remaining, Speed;
        public Color Color;
    }

    public override void OnSceneWasLoaded(int index,string name)
    {
        if(name=="Main") main = true;
    }

    public override void OnSceneWasUnloaded(int index,string name)
    {
        if(name!="Main") return;
        main = registered = held = failed = spraying = false;
        listed = false;
        Hints(0);
        hintFailed=false;
        hardware=null;
        nextShop = 0;
        runs.Clear();
        wetPaint.Clear();
        spongeHeld=false;
        wiping=false;
        ClosePicker();
        ReleaseCan();
        var old = paint;
        paint = null;
        old?.Dispose();
    }

    public override void OnApplicationQuit() => paint?.Dispose();

    void RegisterCan()
    {
        RegisterTool(Id,"Drip Spray Can","Freehand spray paint. Hold right click for colors and caps.",Price,"Icon.png");
        RegisterTool(SpongeId,"Drip Sponge","Hold left click and wipe away Drip paint.",12,"Sponge.png");
        registered=true;
    }

    void RegisterTool(string id,string name,string description,float price,string icon)
    {
        var eq = ItemCreator.CreateEquippableBuilder()
            .CreateViewmodelEquippable(id==Id?"DripCan":"DripSponge")
            .WithViewmodelTransform(new Vector3(.15f,-.15f,.3f),Vector3.zero,Vector3.one)
            .WithInteraction(canInteract:false,canPickup:false).Build();
        ItemCreator.CreateBuilder()
            .WithBasicInfo(id,name,description,
                S1API.Items.ItemCategory.Tools)
            .WithStackLimit(1).WithPricing(price,.4f)
            .WithLegalStatus(S1API.Items.LegalStatus.Legal)
            .WithIcon(Icon(icon)).WithEquippable(eq).Build();
        LoggerInstance.Msg("Registered "+id);
    }

    void Give(PlayerInventory inv,string id=Id)
    {
        if(inv.GetAmountOfItem(id)==0)
        {
            var item = Registry.GetItem(id).GetDefaultInstance(1);
            if(!inv.CanItemFitInInventory(item,1)) { Notice("Inventory full"); return; }
            inv.AddItemToInventory(item);
        }
        foreach(var slot in inv.hotbarSlots)
            if(slot.ItemInstance?.Definition?.ID==id)
            {
                if(inv.EquippedItem?.Definition?.ID!=id) inv.Equip(slot);
                return;
            }
        LoggerInstance.Warning(id+" missing from hotbar after request");
    }

    public override void OnUpdate()
    {
        if (!main || failed) return;
        try { Tick(); }
        catch(Exception ex)
        {
            failed = true;
            held = false;
            Hints(0);
            LoggerInstance.Error("Drip stopped in this scene: "+ex);
            ClosePicker();
            ReleaseCan();
        }
    }

    void Tick()
    {
        if(!registered) RegisterCan();
        if(!Singleton<LoadManager>.InstanceExists) return;
        var load = Singleton<LoadManager>.Instance;
        if(!load.IsGameLoaded || !PlayerSingleton<PlayerInventory>.InstanceExists ||
           !PlayerSingleton<PlayerCamera>.InstanceExists) return;
        var inv = PlayerSingleton<PlayerInventory>.Instance;
        if(!listed && Time.unscaledTime>=nextShop) ListCan();
#if DEBUG
        ShopProbe(inv,load.TimeSinceGameLoaded);
#endif
        var pc = PlayerSingleton<PlayerCamera>.Instance;
        var camera = pc.Camera;
        if(camera==null || !NativeBus.IsConnected || string.IsNullOrEmpty(NativeBus.LocalPlayerId)) return;
        if(NativeBus.IsHost && string.IsNullOrEmpty(load.LoadedGameFolderPath)) return;
        string folder = NativeBus.IsHost ? Path.Combine(load.LoadedGameFolderPath,"Modded","Drip") : null;
#if DEBUG
        if(Environment.GetEnvironmentVariable("DRIP_PROBE") is "wash" or "film" or "gesture")
            folder=Path.Combine(folder,"Wash"+Environment.ProcessId);
#endif
        paint ??= new Paint(folder);
        paint.Sync();
        float dt = Mathf.Min(.06f,Time.deltaTime);
        Flow(dt);
        UpdateFoam(camera.transform,dt);
        paint.Flush();
#if DEBUG
        if(Environment.GetEnvironmentVariable("DRIP_PROBE")=="film")
        {
            FilmProbe(camera);
            return;
        }
        if(Environment.GetEnvironmentVariable("DRIP_PROBE")=="wash" && load.TimeSinceGameLoaded>5 && !surveyed)
            Survey(camera);
        if(Environment.GetEnvironmentVariable("DRIP_PROBE")=="duo")
        {
            DuoProbe(load.TimeSinceGameLoaded);
            paint.Flush();
            return;
        }
        if(Probe(inv,camera,load,folder)) return;
#endif
        bool focus = Application.isFocused;
#if DEBUG
        if(shopStep==3) focus=true;
#endif
        bool request = Input.GetKeyDown(KeyCode.F7);
        bool palette = Input.GetMouseButton(1);
        bool primary = Input.GetMouseButton(0);
        var aim = camera.transform;
        var ray = new Ray(aim.position,aim.forward);
#if DEBUG
        TestControls(load,pc,ref focus,ref request,ref palette,ref primary,ref ray);
        if(gestureTest && load.TimeSinceGameLoaded>4)
        {
            focus=true;
            primary=GestureProbe(camera,pc,inv);
            palette=false;
        }
#endif
        bool enabled = !GameInput.IsTyping && pc.activeUIElements.Count==0 && dt>0 &&
                       inv.EquippingEnabled && (pc.CanLook || picker!=null || dragCamera!=null) && focus;
#if DEBUG
        if(shopStep==3 && Environment.GetEnvironmentVariable("DRIP_PROBE")=="wash")
        {
            enabled=true;
            WashProbe(folder,ref primary,ref ray);
            palette=washStep==4 && Time.time-washStart<12;
        }
#endif
        if(enabled && request) Give(inv);
        var tool=enabled?inv.EquippedItem?.Definition?.ID:null;
        if(spongeHeld!=(tool==SpongeId))
        {
            ReleaseDrag();
            reach=glide=compression=pressSpeed=0;
            lastSurface=null;
            Stop();
            ClosePicker();
            spongeHeld=tool==SpongeId;
        }
        held = spongeHeld || tool==Id;
        Hints(!held?0:spongeHeld?2:palette?3:1);
        if(spongeHeld) palette=false;
        if(sponge!=null && !spongeHeld) sponge.SetActive(false);
        if(can!=null && spongeHeld) can.SetActive(false);
        if (!held)
        {
            ClosePicker();
            Stop();
            if(can!=null) can.SetActive(false);
            return;
        }
        if (palette && picker==null)
        {
            picker = pc;
            pc.SetCanLook(false);
            pc.FreeMouse();
        }
        if(!palette) ClosePicker();
        if (Input.GetKeyDown(KeyCode.Z))
        {
            runs.Clear();
            wetPaint.Clear();
            Stop();
            paint.Undo(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
            waitForRelease = true;
        }
        if(palette) waitForRelease = true;
        if(!primary) waitForRelease = false;
        bool down = !waitForRelease && !palette && primary;
        bool hit = spongeHeld?DragAim(pc,camera,ray,down,dt,out var h):Targets.Aim(ray,out h);
        preview = hit ? camera.pixelHeight*(spongeHeld?Paint.WipeRadius:Radius(h.distance)) /
            (2*h.distance*Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f)) : 0;
        if(spongeHeld)
        {
            if(down && hit) Wipe(h);
            else Stop();
            UpdateSponge(aim,down && hit,h,dt);
        }
        else
        {
            if(down && hit) Spray(h,dt);
            else Stop();
            UpdateCan(aim,down,dt);
        }
        paint.Flush();
    }

    void Stop()
    {
        if(!spraying && !wiping) return;
        wiping=false;
        spraying = false;
        previous = default;
        paint.End();
    }

    void Spray(RaycastHit hit,float dt)
    {
        float radius = Radius(hit.distance);
        float travel = spraying ? Vector3.Distance(previous.point,hit.point) : 0;
        bool continuous = spraying && previous.collider==hit.collider && travel<.65f &&
                          Vector3.Dot(previous.normal,hit.normal)>.75f;
        int n = continuous ? Mathf.Clamp(Mathf.CeilToInt(travel/(radius*.34f)),1,96) : 1;
        var ink = Ink;
        ink.a = 1-Mathf.Exp(-pressure*dt*28/n);
        for(int i=1;i<n;i++)
        {
            float f = (float)i/n;
            var p = Vector3.Lerp(previous.point,hit.point,f);
            var normal = Vector3.Lerp(previous.normal,hit.normal,f);
            if(hit.collider.Raycast(new Ray(p+normal*.05f,-normal),out var mid,.1f))
                paint.Dab(mid,radius,ink);
        }
        Guid owner = paint.Dab(hit,radius,ink);
        var down = Vector3.ProjectOnPlane(Vector3.down,hit.normal);
        var spot=down.sqrMagnitude>.0625f ? Deposit(hit,radius,dt*pressure) : null;
        if(spot!=null && spot.Amount>.41f && runs.Count<14)
        {
            spot.Amount = .16f;
            float offset = (float)random.NextDouble()-.5f;
            var start = hit.point+Vector3.Cross(down.normalized,hit.normal)*radius*offset;
            if(hit.collider.Raycast(new Ray(start+hit.normal*.035f,-hit.normal),out var head,.07f))
                runs.Add(new Run { Hit=head, Owner=owner, Width=Mathf.Clamp(radius*.105f,.0025f,.009f),
                    Remaining=.08f+(float)random.NextDouble()*.24f,Speed=.025f,Color=Ink });
        }
        previous = hit;
        spraying = true;
    }

    void Flow(float dt)
    {
        if(dt<=0 || runs.Count==0) return;
        for(int i=runs.Count-1;i>=0;i--)
        {
            var run = runs[i];
            run.Speed = Mathf.Min(.14f,run.Speed+dt*.11f);
            run.Travel += run.Speed*dt*Mathf.Clamp01(run.Remaining/.04f+.13f);
            if(run.Travel<run.Width*.5f) continue;
            float length = run.Travel;
            run.Travel = 0;
            int steps = Mathf.CeilToInt(length/(run.Width*.6f));
            for(int j=0;j<steps;j++)
            {
                var h = run.Hit;
                var down = Vector3.ProjectOnPlane(Vector3.down,h.normal);
                if(h.collider==null || down.magnitude<.25f || !h.collider.Raycast(
                    new Ray(h.point+down.normalized*(length/steps)+h.normal*.015f,-h.normal),out run.Hit,.03f))
                { run.Remaining = 0; break; }
                run.Remaining -= length/steps;
                paint.Dab(run.Hit,run.Width*(run.Remaining<.006f ? 1.48f : 1),run.Color,run.Owner);
            }
            if(run.Remaining<=0) runs.RemoveAt(i);
        }
        if(!spraying && !wiping && runs.Count==0) paint.End();
    }
}
