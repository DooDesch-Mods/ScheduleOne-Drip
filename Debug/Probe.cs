#if DEBUG
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.Persistence;
using UnityEngine;

namespace Drip;
public sealed partial class Mod
{
    int phase;
    float start;
    int step;
    void DuoProbe(float seconds)
    {
        if(Environment.GetEnvironmentVariable("DRIP_PROBE")!="duo" || seconds<3 || step==6) return;
        bool host=NativeBus.IsHost;
        void Dot(float x, Color color)
        {
            if(!Physics.Raycast(new Ray(new Vector3(x,1.8f,-20.7f),Vector3.forward),out var h,3,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) throw new Exception("Test wall missing");
            paint.Dab(h,.11f,color);
            paint.End();
        }
        if(host && step==0)
        {
            var tent=GameObject.Find("/Map/SpecialCustomerCamps/HippiesCamp(Clone)/Container/Props/Tent_Hippie_Large/Tent_Hippie01/Nav");
            if(tent==null) throw new Exception("Test tent not found");
            var surface=tent.GetComponent<Collider>();
            var center=surface.bounds.center;
            if(!surface.Raycast(new Ray(center+Vector3.up*8,Vector3.down),out var h,16))
                throw new Exception("Test tent roof missed");
            paint.Dab(h,.11f,Color.magenta);
            paint.End();
            LoggerInstance.Msg("PASS host mark before join");
            step=1;
        }
        if(!host && step==0 && paint.Visible==1)
        {
            LoggerInstance.Msg("PASS client late join restored host mark");
            start=Time.time;
            step=1;
        }
        if(!host && step==1)
        {
            if(Time.time-start<1.4f)
            {
                if(!Physics.Raycast(new Ray(new Vector3(192,1.8f,-20.7f),Vector3.forward),out var h,3,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) throw new Exception("Test wall missing");
                hue=.5f;
                Spray(h,Time.deltaTime);
                return;
            }
            if(spraying && runs.Count==0) throw new Exception("Client created no drips");
            Stop();
            if(runs.Count!=0) return;
        }
        if(host && step==1 && paint.Visible==2)
        {
            LoggerInstance.Msg("PASS host received client mark");
            Dot(192.4f,Color.yellow);
            step=2;
        }
        if(!host && step==1 && paint.Visible==3)
        {
            LoggerInstance.Msg("PASS client received host changes");
            paint.Undo(false); step=2;
        }
        if(host && step==2 && paint.Visible==2)
        {
            LoggerInstance.Msg("PASS host received undo");
            Dot(192.8f,Color.green); step=3;
        }
        if(!host && step==2 && paint.Visible==3)
        {
            paint.Undo(true); step=3;
        }
        if(host && step==3 && paint.Visible==4)
        {
            LoggerInstance.Msg("PASS host received redo");
            Dot(191.2f,Color.white); step=4;
        }
        if(!host && step==3 && paint.Visible==5)
        {
            LoggerInstance.Msg("PASS client converged 5 strokes"); step=4;
        }
        if(step==4)
        {
            initial=paint.Pigment;
            if(!host)
            {
                if(!Targets.Aim(new Ray(new Vector3(192.4f,1.8f,-20.7f),Vector3.forward),out var hit)
                    || !paint.Scrub(hit,picked) || paint.Pigment>=initial)
                    throw new Exception("Client failed to erase host dot");
                paint.Dampen(hit);
                paint.End();
                LoggerInstance.Msg($"PASS guest scrubbed host paint {initial}->{paint.Pigment}");
            }
            step=5;
        }
        if(host && step==5 && paint.Count==6)
        {
            if(paint.WaterCount!=1) throw new Exception($"Host expected one wet spot, received {paint.WaterCount}");
            LoggerInstance.Msg("PASS host received wet film");
            if(paint.Pigment>=initial) throw new Exception("Host wipe did not remove paint");
            LoggerInstance.Msg($"PASS host received wipe {initial}->{paint.Pigment}");
            Dot(191f,Color.blue);
        }
        if(step==5 && paint.Count==7)
        {
            LoggerInstance.Msg($"Canvas digest {paint.SampleDigest()} pigment {paint.Pigment}");
            step=6;
        }
    }
    readonly bool controls = Environment.GetEnvironmentVariable("DRIP_PROBE")=="controls";
    int before;
    void TestControls(LoadManager load,PlayerCamera pc,ref bool focus,ref bool request,
        ref bool palette,ref bool primary,ref Ray ray)
    {
        if(!controls || phase==5 || load.TimeSinceGameLoaded<5) return;
        focus=true;
        ray=new Ray(new Vector3(192,1.8f,-20.7f),Vector3.forward);
        request=phase==0;
        palette=phase==1 || phase==2;
        primary=phase==4;
        switch(phase)
        {
            case 0:
                before=paint.Count;
                phase=1;
                break;
            case 1:
                if(!held) throw new Exception($"Equip failed: look={pc.CanLook} ui={pc.activeUIElements.Count}");
                LoggerInstance.Msg("PASS can request and equip");
                start=Time.time; phase=2;
                break;
            case 2:
                if(Time.time-start>2)
                {
                    if(picker==null || pc.CanLook || Mathf.Abs(hue-.5f)>.01f)
                        throw new Exception($"Picker failed: hue={hue} look={pc.CanLook}");
                    LoggerInstance.Msg("PASS picker and cyan selection");
                    phase=3;
                }
                break;
            case 3:
                phase=4; start=Time.time;
                break;
            case 4:
                if(Time.time-start>1)
                {
                    if(!pc.CanLook || paint.Count!=before+1 || runs.Count==0)
                        throw new Exception($"Spray failed: look={pc.CanLook} strokes={paint.Count-before} runs={runs.Count}");
                    LoggerInstance.Msg("PASS look restored, primary spray and wet runs");
                    primary=false;
                    phase=5;
                }
                break;
        }
    }
    bool Probe(PlayerInventory inv,Camera camera,LoadManager load,string folder)
    {
        if(Environment.GetEnvironmentVariable("DRIP_PROBE")!="1" || phase==4) return false;
        if(load.TimeSinceGameLoaded<4 || !inv.EquippingEnabled) return false;
        var t = camera.transform;
        if(phase==0)
        {
            if(paint.Count!=0) throw new Exception("Test requires a blank Drip save");
            Give(inv);
            phase=1;
            start=Time.time;
            return true;
        }
        if(inv.EquippedItem?.Definition?.ID!=CanId) throw new Exception("Test equip failed");
        held = true;
        if(phase==1)
        {
            start=Time.time;
            phase=2;
            LoggerInstance.Msg("PASS equipped "+inv.EquippedItem.Definition.ID);
        }
        float elapsed=Time.time-start;
        bool down = elapsed<3.6f || elapsed>=4 && elapsed<7.9f || elapsed>=8 && elapsed<8.7f;
        UpdateCan(t,down,Time.deltaTime);
        if(down)
        {
            int layer = elapsed<4?0:elapsed<8?1:2;
            cap = 2-layer;
            hue = layer==0?.72f:.956f;
            saturation = layer==2?.09f:.9f;
            pressure = 1;
            float f = Mathf.Min(1,(elapsed-layer*4)/3);
            if(layer==2) f=.05f+.48f*f;
            float a = (f+.5f)*2*Mathf.PI;
            float s = layer==2?.043f:.05f;
            float x = s*16*Mathf.Pow(Mathf.Sin(a),3);
            float y = s*(13*Mathf.Cos(a)-5*Mathf.Cos(2*a)-2*Mathf.Cos(3*a)-Mathf.Cos(4*a));
            var eye = new Vector3(192,1.8f,-20.7f);
            var p = new Vector3(192+x,2.03f+y-(layer==0?.06f:0),-18.55f);
            if(!Physics.Raycast(new Ray(eye,p-eye),out var h,3,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                || !h.collider.name.StartsWith("LowerWalls")) throw new Exception("Test ray missed barn: "+h.collider?.name);
            Spray(h,Mathf.Min(.06f,Time.deltaTime));
        }
        else Stop();
        paint.Flush();
        if(elapsed>13 && phase==2)
        {
            LoggerInstance.Msg("Probe runs remaining "+runs.Count);
            paint.Undo(false);
            if(paint.Count!=2) throw new Exception("Undo failed, count "+paint.Count);
            paint.Undo(true);
            paint.Flush();
            paint.Save();
            paint.Dispose();
            paint=new Paint(folder);
            if(paint.Count!=3) throw new Exception("Reload failed");
            LoggerInstance.Msg("PASS undo redo reload");
            phase=3;
        }
        preview=26;
        if(phase==3) { hue=.956f; saturation=.9f; phase=4; }
        return true;
    }
}
#endif
