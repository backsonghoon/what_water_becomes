// Run on a fresh RunoffValidation copy after the scene advances for 1 s.
// --file Tools/Level/VerifyExchange.cs --entry VerifyExchange.Main --args '[60]'
// For the 95 s stress case use --entry VerifyExchange.Flood -- --timeout 295
using System;
using System.Reflection;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using WhatWaterBecomes;
using Object=UnityEngine.Object;

public static class VerifyExchange
{
    const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;

    static object Read(object source,string name) => source.GetType().GetField(name,Flags).GetValue(source);
    static void Check(bool ok,string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    // Include columns below the draw threshold and droplets which have
    // not yet hit. Access state only between simulation steps.
    static double Stored(object list,string key,bool changes=false)
    {
        var type=list.GetType();
        int count=(int)type.GetProperty("Length").GetValue(list);
        var element=type.GetProperty("Item");
        var value=element.PropertyType.GetField(key,Flags);
        var pending=changes ? element.PropertyType.GetField("change",Flags) : null;
        double sum=0;
        object[] index=new object[1];
        for (int i=0;i<count;i++)
        {
            index[0]=i;
            var item=element.GetValue(list,index);
            double amount=(double)value.GetValue(item);
            if (changes) amount+=(double)pending.GetValue(item);
            Check(amount>=-1e-10,"Negative water column.");
            sum+=amount;
        }
        return sum;
    }

    // Add the part between the mouth and the newest complete packet.
    // Until the leading hemisphere emerges, this is the entire stream.
    static double InFlight(object jet)
    {
        var flight=Read(jet,"flight");
        if (flight==null || (int)flight.GetType().GetProperty("Count").GetValue(flight)==0) return 0;
        var history=(Array)Read(flight,"history");
        int count=(int)Read(flight,"count"), head=(int)Read(flight,"head");
        var value=history.GetType().GetElementType().GetField("volume",Flags);
        const double horizontal=54*.7071067811865476;
        double seconds=(float)Read(flight,"remainder")/horizontal;
        if (count==0) seconds+=.77/54-(float)Read(flight,"spacing")/horizontal;
        double sum=seconds*2.4;
        for (int k=0;k<count;k++)
            sum+=(double)value.GetValue(history.GetValue((head+history.Length-k)%history.Length));
        return sum;
    }

    public static async Task<string> Main(int fps=30)
    {
        var river=Object.FindAnyObjectByType<ValleyRiver>();
        var actor=Object.FindAnyObjectByType<WaterPlayer>();
        Check(Application.isPlaying && river && river.gameObject.scene.name=="RunoffValidation" &&
              river.AddedVolume==0 && actor,"Use a fresh RunoffValidation play session.");
        Check(fps==15 || fps==30 || fps==60 || fps==120,"Expected 15, 30, 60 or 120 fps.");
        var runoff=Read(river,"runoff");
        var flow=Read(river,"flow");
        var mass=(NativeArray<double>)Read(flow,"pulse");
        var inlet=(NativeArray<double>)Read(flow,"inflow");
        var spray=Read(Read(river,"wake"),"spray");
        var jet=spray.GetType().GetProperty("JetStream").GetValue(spray);
        var drops=(Array)Read(spray,"drops");
        var carried=drops.GetType().GetElementType().GetField("volume",Flags);
        int frame=-12;
        int start=3*fps, stop=5*fps;
        bool done=false,jumped=false,water=false,bank=false;
        double err=0,ledger=0,air=0,ground=0,net=0,exchange=0,offshore=0;
        Exception failure=null;
        var capture=Time.captureDeltaTime;
        var old=Keyboard.current;
        var device=InputSystem.AddDevice<Keyboard>();
        float begin=Time.realtimeSinceStartup;

        void Sample()
        {
            var grid=Read(runoff,"grid");
            double dx=river.spacing/3;
            double pending=0;
            net=0;
            for (int k=0;k<mass.Length;k++)
            {
                net+=mass[k]*river.spacing*river.spacing;
                pending+=inlet[k];
            }
            ledger=Math.Max(ledger,Math.Abs(net-river.AddedVolume));
            ground=Stored(Read(grid,"water"),"depth",true)*dx*dx;
            air=Stored(Read(grid,"falls"),"volume");
            int n=(int)Read(spray,"dropCount");
            for (int i=0;i<n;i++) air+=(double)carried.GetValue(drops.GetValue(i));
            if (frame<=start)
            {
                exchange=Math.Max(exchange,air);
                offshore=Math.Max(offshore,ground);
            }
            air+=InFlight(jet);
            double expected=2.4*Math.Max(0,(Math.Min(stop,frame)-start)/(double)fps-.11);
            err=Math.Max(err,Math.Abs(net+pending+ground+air-expected));
        }

        void Input()
        {
            if (done || InputState.currentUpdateType!=InputUpdateType.Dynamic) return;
            try
            {
                if (frame==-12)
                {
                    var motor=actor.GetComponent<CharacterController>();
                    actor.enabled=motor.enabled=false;
                    actor.transform.SetPositionAndRotation(river.transform.TransformPoint(new Vector3(14.25f,.57f,0)),
                        river.transform.rotation*Quaternion.Euler(0,90,0));
                    actor.enabled=motor.enabled=true;
                    Physics.SyncTransforms();
                    motor.Move(Vector3.down*.96f);
                }
                if (frame>=0)
                {
                    jumped|=actor.JumpProgress>0 && actor.JumpProgress<1;
                    var p=river.transform.InverseTransformPoint(actor.transform.position);
                    bool wet=river.SampleWater(actor.transform.position,out _,out _);
                    water|=wet;
                    bank|=!wet && p.x>16;
                    if (frame%Math.Max(1,fps/12)==0 || frame==stop+1) Sample();
                }
                var state=frame==0 ? new KeyboardState(Key.Space) :
                    frame==fps ? new KeyboardState(Key.D,Key.LeftShift) :
                    frame==start ? new KeyboardState(Key.Digit2,Key.A) :
                    frame==stop ? new KeyboardState(Key.Numpad2) :
                    frame==start+fps/3 ? new KeyboardState(Key.Digit1,Key.A) :
                    frame==start+fps ? new KeyboardState(Key.LeftShift,Key.A) :
                    frame>start && frame<start+fps ? new KeyboardState(Key.A) :
                    frame>start+fps && frame<stop ? new KeyboardState(Key.W) : new KeyboardState();
                InputSystem.QueueStateEvent(device,state);
                done=++frame>9*fps;
            }
            catch (Exception e) { failure=e; done=true; }
        }
        try
        {
            Time.captureDeltaTime=1f/fps;
            device.MakeCurrent();
            InputSystem.onBeforeUpdate+=Input;
            while (!done && Time.realtimeSinceStartup-begin<110) await Task.Yield();
            if(failure!=null) throw failure;
            string result=$"{fps} fps. Jump {jumped}, water {water}, bank {bank}. Before jet air {exchange:F5} "+
                $"and ground {offshore:F5} m³ peak. Final lake {net:F6}, ground {ground:F6}, air {air:F6} m³. "+
                $"Max error {err:E3} m³, ledger {ledger:E3}.";
            Check(done && jumped && water && bank && exchange>.002 && offshore>.0001 &&
                  air<.0001 && err<.001 && ledger<.00001,result);
            return result;
        }
        finally
        {
            InputSystem.onBeforeUpdate-=Input;
            Time.captureDeltaTime=capture;
            InputSystem.RemoveDevice(device);
            if (old!=null) old.MakeCurrent();
        }
    }

    // Simultaneous inflow at the bank, the four hollows and the far
    // hillside. No player input. Check active and receding water.
    public static async Task<string> Flood()
    {
        var river=Object.FindAnyObjectByType<ValleyRiver>();
        Check(Application.isPlaying && river && river.gameObject.scene.name=="RunoffValidation" &&
              river.AddedVolume==0,"Use a fresh RunoffValidation play session.");
        var runoff=Read(river,"runoff");
        var flow=Read(river,"flow");
        var mass=(NativeArray<double>)Read(flow,"pulse");
        var inlet=(NativeArray<double>)Read(flow,"inflow");
        var wake=Read(river,"wake");
        var pour=wake.GetType().GetMethod("Pour");
        var capture=Time.captureDeltaTime;
        float begin=Time.realtimeSinceStartup;
        const int fps=15, active=fps*60, limit=fps*95;
        int frame=0; bool done=false;
        Exception failure=null;
        double worst=0,ledger=0,peak=0,maxLand=0,low=0,ground=0;
        string timeline="";
        Vector3 Site(float x,float z)
        {
            var p=river.transform.TransformPoint(new Vector3(x,82,z));
            Check(Physics.Raycast(p,Vector3.down,out var hit,105),"Missing ground");
            return hit.point;
        }
        var locations=new [] {Site(15,0),Site(39,9),Site(-62,-22),Site(-8,-114),Site(132,-80),Site(52,82)};
        var args=new object[]{locations[0],Vector3.up,Vector3.down*48,2.4/fps,.65f};
        void Input()
        {
            if(done || InputState.currentUpdateType!=InputUpdateType.Dynamic) return;
            try
            {
                if(frame%fps==0)
                {
                    var grid=Read(runoff,"grid");
                    double dx=river.spacing/3;
                    double pending=0,net=0;
                    for(int i=0;i<mass.Length;i++)
                    {
                        net+=mass[i]*river.spacing*river.spacing;
                        pending+=inlet[i];
                        low=Math.Min(low,mass[i]);peak=Math.Max(peak,mass[i]);
                    }
                    ledger=Math.Max(ledger,Math.Abs(net-river.AddedVolume));
                    ground=Stored(Read(grid,"water"),"depth",true)*dx*dx;
                    double air=Stored(Read(grid,"falls"),"volume");
                    maxLand=Math.Max(maxLand,ground);
                    double sum=net+pending+ground+air;
                    worst=Math.Max(worst,Math.Abs(sum-Math.Min(frame,active)*locations.Length*2.4/fps));
                    if(frame%(15*fps)==0 || frame==limit)
                        timeline+=$" {frame/fps}s lake {net:F3} ground {ground:F3} air {air:F4}.";
                }
                if(frame<active)
                    foreach(var site in locations){args[0]=site; pour.Invoke(wake,args);}
                done=++frame>limit;
            }
            catch(Exception e){failure=e;done=true;}
        }
        try
        {
            Time.captureDeltaTime=1f/fps;
            InputSystem.onBeforeUpdate+=Input;
            while (!done && Time.realtimeSinceStartup-begin<270) await Task.Yield();
            if(failure!=null) throw failure;
            string s=$"60 s x {locations.Length} test inlets, 35 s tail. done={done} frame={frame}, error={worst:E3} "+
                $"ledger={ledger:E3} maxLand={maxLand:F3} m³ range=[{low:F4},{peak:F4}] m. "+timeline;
            Check(done && worst<.0001 && ledger<.00001 && peak<3 && low>-.25 && maxLand>30 && river.AddedVolume>100,s);
            return s;
        }
        finally
        {
            InputSystem.onBeforeUpdate-=Input;
            Time.captureDeltaTime=capture;
        }
    }
}
