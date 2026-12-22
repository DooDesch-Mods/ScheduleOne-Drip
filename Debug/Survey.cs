#if DEBUG
using UnityEngine;
using Il2CppScheduleOne.Audio;
using Il2CppScheduleOne.Core.Audio;
using Il2CppScheduleOne.DevUtilities;
namespace Drip;
public sealed partial class Mod
{
    bool surveyed;
    int washStep,initial,after;
    float washStart;
    bool multicolor,heard;
    bool cleanChecked;
    readonly bool gestureTest=Environment.GetEnvironmentVariable("DRIP_PROBE")=="gesture";
    Vector2 gestureDelta,lastPointer;
    bool GestureProbe(Camera camera,Il2CppScheduleOne.PlayerScripts.PlayerCamera pc,
        Il2CppScheduleOne.PlayerScripts.PlayerInventory inv)
    {
        if(Singleton<Il2CppScheduleOne.UI.GameplayMenu>.InstanceExists &&
            Singleton<Il2CppScheduleOne.UI.GameplayMenu>.Instance.IsOpen)
            Singleton<Il2CppScheduleOne.UI.GameplayMenu>.Instance.Close();
        if(phase==0)
        {
            Give(inv,SpongeId);
            if(Mathf.Abs(camera.transform.position.x-59.9f)>.12f) return false;
            phase=1;
            start=Time.time;
        }
        float elapsed=Time.time-start;
        float age=elapsed%9;
        bool down=age<6;
        var aim=new Vector2(.42f*Mathf.Sin(age*2.9f),.14f*Mathf.Sin(age*1.6f));
        gestureDelta=(aim-lastPointer)*Mathf.Rad2Deg;
        lastPointer=down?aim:Vector2.zero;
        if(age>1 && age<5 && phase==1 && wiping && reach==1)
        {
            if(pc.CanLook || (sponge.transform.position-previous.Point).magnitude>.06f ||
               Vector3.Dot(sponge.transform.up,previous.Normal)<.96f) throw new Exception("Scrub contact or look lock failed");
            LoggerInstance.Msg($"PASS drag {previous.Surface.Transform.name} at {contact}, velocity {velocity.magnitude:F2}");
            phase=2;
        }
        if(age>6.5f && phase==2)
        {
            if(!pc.CanLook || dragCamera!=null || reach!=0 || scrub.Source.isPlaying)
                throw new Exception($"Scrub release: look={pc.CanLook}, owned={dragCamera!=null}, reach={reach}, playing={scrub.Source.isPlaying}, ui={pc.activeUIElements.Count}");
            LoggerInstance.Msg("PASS drag released, look restored and sound stopped");
            phase=1;
        }
        return down;
    }
    void FilmProbe(Camera camera)
    {
        if((camera.transform.position-new Vector3(192,2,-19.9f)).magnitude>.1f || phase==4) return;
        if(phase==0)
        {
            initial=paint.Pigment;
            start=Time.time;
            phase=1;
        }
        float age=Time.time-start;
        void Swipe(float y)
        {
            for(int i=-12;i<=12;i++)
            {
                var ray=new Ray(new Vector3(192+i*.04f,y,-19.9f),Vector3.forward);
                if(!Targets.Aim(ray,out var h)) throw new Exception("Test wall missing");
                Wipe(h);
            }
            Stop();
            paint.Flush();
            if(paint.WaterCount==0) throw new Exception("No water on wall");
            LoggerInstance.Msg($"Film {age:F2}s spots {paint.WaterCount}");
        }
        if(phase==1 && age>2) { Swipe(2.2f); Swipe(1.8f); phase=2; }
        if(phase==2 && age>14) { Swipe(1.8f); phase=3; }
        if(phase==3 && age>35)
        {
            if(paint.WaterCount!=0) throw new Exception($"Film retained {paint.WaterCount} spots at {age}s");
            if(initial!=paint.Pigment) throw new Exception($"Test pigment changed {initial}->{paint.Pigment}");
            LoggerInstance.Msg("PASS film evaporated, no paint change");
            phase=4;
        }
    }
    void CheckSound(ToolSound sound,float level)
    {
        var manager=Singleton<AudioManager>.Instance;
        var master=manager.MasterVolume;
        var fx=manager.GetVolume(EAudioType.FX,false);
        var source=sound.Source;
        if(source.outputAudioMixerGroup!=manager.MainGameMixer) throw new Exception("Wrong mixer: "+source.name);
        void Check(float expected)
        {
            if(Mathf.Abs(source.volume-expected)>.0001f)
                throw new Exception($"{source.name} expected {expected}, got {source.volume}");
        }
        try
        {
            manager.SetMasterVolume(.5f);
            manager.SetVolume(EAudioType.FX,.4f);
            Check(level*.2f);
            manager.SetVolume(EAudioType.FX,0);
            Check(0);
            manager.SetMasterVolume(0);
            manager.SetVolume(EAudioType.FX,1);
            Check(0);
        }
        finally
        {
            manager.SetVolume(EAudioType.FX,fx);
            manager.SetMasterVolume(master);
        }
        Check(level*master*fx);
        LoggerInstance.Msg("PASS mixer, master and FX scaling, mute and restore: "+source.name);
    }
    void WashProbe(string folder,ref bool down,ref Ray ray)
    {
        down=false;
        if(washStep==0)
        {
            foreach(var tint in new[]{Color.magenta,Color.cyan})
            {
                for(int i=-24;i<=24;i++)
                {
                    var target=new Ray(new Vector3(192+i*.035f,tint==Color.cyan?1.84f:1.75f,-20.7f),Vector3.forward);
                    if(!Targets.Aim(target,out var hit)) throw new Exception("Test wall rejected");
                    paint.Dab(hit,.112f,tint);
                }
                paint.End();
            }
            paint.Flush();
            initial=paint.Pigment;
            paint.Save();
            paint.Dispose();
            paint=new Paint(folder);
            if(paint.Pigment!=initial || initial==0) throw new Exception("Initial paint restore failed");
            LoggerInstance.Msg("PASS restored both colors, waiting for barn camera");
            washStep=1;
            washStart=Time.time;
        }
        if(washStep==1 && Time.time-washStart<6)
        {
            down=true;
            ray=new Ray(new Vector3(192,2.4f,-20.7f),Vector3.forward);
            if(Time.time-washStart>1 && !cleanChecked)
            {
                if(bubbles.Count==0 || picked.Count!=0 || paint.Count!=2 || paint.Pigment!=initial)
                    throw new Exception("Clean bubbles missing or changed canvas");
                CheckSound(scrub,.08f*.18f);
                cleanChecked=true;
                LoggerInstance.Msg($"PASS clean surface, {bubbles.Count} bubbles, unchanged canvas");
            }
            return;
        }
        if(washStep==1 && (ray.origin-new Vector3(192,1.8f,-20.7f)).magnitude<.1f)
        {
            washStart=Time.time; washStep=2;
        }
        if(washStep==2)
        {
            float elapsed=Time.time-washStart;
            if(picked.Count>=2 && bubbles.Count>0) multicolor=true;
            if(!heard && scrub!=null && scrub.Source.isPlaying && scrub.Source.timeSamples>0 && picked.Count>0 && elapsed>1)
            {
                CheckSound(scrub,.135f*(.18f+.82f*glide));
                heard=true;
            }
            if(elapsed<12)
            {
                down=true;
                ray=new Ray(new Vector3(191.42f+.095f*elapsed,1.8f,-20.7f),Vector3.forward);
                return;
            }
            Stop();
            after=paint.Pigment;
            if(!multicolor || after<=0 || after>=initial) throw new Exception($"Wipe failed {initial}->{after} multi={multicolor}");
            if(!heard) throw new Exception("Scrub clip did not advance");
            var watch=System.Diagnostics.Stopwatch.StartNew();
            paint.Undo(false);
            paint.Flush();
            LoggerInstance.Msg($"PASS scrub playback, undo and mesh flush {watch.Elapsed.TotalMilliseconds:F3} ms");
            if(paint.Pigment!=initial) throw new Exception("Wipe undo failed");
            paint.Undo(true);
            if(paint.Pigment!=after) throw new Exception("Wipe redo failed");
            paint.Save();
            paint.Dispose();
            paint=new Paint(folder);
            if(paint.Pigment!=after) throw new Exception("Wipe reload failed");
            LoggerInstance.Msg($"PASS multicolor foam and partial wipe {initial}->{after}, undo redo reload");
            washStep=3;
            washStart=Time.time;
        }
        if(washStep==3 && Time.time-washStart>1)
        {
            if(scrub.Source.isPlaying) throw new Exception("Scrub did not stop");
            if(!Targets.Aim(new Ray(new Vector3(192,2.4f,-20.7f),Vector3.forward),out var wall)) throw new Exception("No test wall");
            for(int i=0;i<5;i++)
            {
                Spray(wall,.05f);
                Stop();
                wetPaint[^1].Last-=.2f;
            }
            if(runs.Count!=0) throw new Exception("Early drip");
            wetPaint[^1].Last-=DryTime;
            Spray(wall,.05f);
            Stop();
            if(wetPaint[^1].Amount>.05f) throw new Exception("Stale wetness");
            for(int i=0;i<13;i++)
            {
                wetPaint[^1].Last-=.2f;
                Spray(wall,.05f);
                Stop();
            }
            if(runs.Count==0) throw new Exception("No drip after separate passes");
            Dry(wall);
            if(wetPaint.Count!=0) throw new Exception("Sponge left wetness");
            LoggerInstance.Msg("PASS sound stopped, dry timeout, repeated bursts, sponge clears wetness");
            Give(Il2CppScheduleOne.DevUtilities.PlayerSingleton<Il2CppScheduleOne.PlayerScripts.PlayerInventory>.Instance);
            washStart=Time.time;
            washStep=4;
        }
        if(washStep==4 && Time.time-washStart>1)
        {
            hiss.Update(true,.22f,3,.1f);
            CheckSound(hiss,.22f);
            hiss.Update(false,.22f,3,.1f);
            washStep=5;
        }
    }
    void Survey(Camera camera)
    {
        surveyed=true;
        var seen=new HashSet<int>();
        var origin=camera.transform.position;
        int original=0,rejected=0;
        for(int pitch=-90;pitch<=90;pitch+=15)
        for(int yaw=0;yaw<360;yaw+=20)
        {
            var ray=new Ray(origin,Quaternion.Euler(pitch,yaw,0)*Vector3.forward);
            if(!Physics.Raycast(ray,out var h,3.8f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
            original++;
            var c=h.collider;
            bool ok=Targets.Visible(c,h.point,false);
            if(!ok) rejected++;
            if(seen.Add(c.GetInstanceID()))
                LoggerInstance.Msg($"Survey {c.transform.parent?.name}/{c.name} {LayerMask.LayerToName(c.gameObject.layer)} old={h.distance:F2} visible={ok}");
        }
        LoggerInstance.Msg($"Survey baseline {original}, excluded {rejected}");
        var wall=new Ray(new Vector3(192,1.8f,-20.7f),Vector3.forward);
        if(Physics.Raycast(wall,out var hit,3.8f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            LoggerInstance.Msg($"Barn {hit.collider.name} visible={Targets.Aim(wall,out var _)}");
    }
}
#endif
