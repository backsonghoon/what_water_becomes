// Unity Pipeline on a fresh RunoffValidation copy in Play Mode.
// script run --file Tools/Level/VerifyLake.cs --entry VerifyLake.Main -- --timeout 120
using System;
using System.Reflection;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using WhatWaterBecomes;
using static UnityEngine.Mathf;

public static class VerifyLake
{
    static void Check(bool value,string reason)
    {
        if (!value) throw new InvalidOperationException(reason);
    }

    // Inspect stored mass directly. Integrating the rendered colour or
    // counting foam particles cannot detect a double-delivered parcel.
    static object Read(object owner,string field) => owner.GetType()
        .GetField(field,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).GetValue(owner);

    public static async Task<string> Main()
    {
        var river=UnityEngine.Object.FindAnyObjectByType<ValleyRiver>();
        Check(Application.isPlaying && river && river.gameObject.scene.name=="RunoffValidation" &&
              river.AddedVolume==0,"Use a fresh Play session in RunoffValidation.");
        var flow=Read(river,"flow");
        var mass=(NativeArray<double>)Read(flow,"pulse");
        var nodes=river.Channel.vertices;
        var block=new MaterialPropertyBlock();
        var renderer=river.GetComponent<MeshRenderer>();
        var film=river.transform.Find("Hillside water").GetComponent<MeshRenderer>();
        var mesh=film.GetComponent<MeshFilter>().sharedMesh;
        var stream=new System.Collections.Generic.List<Vector4>();
        var target=river.transform.TransformPoint(new Vector3(0,.17f,-11));
        var wake=Read(river,"wake");
        var spray=Read(wake,"spray");
        var jet=spray.GetType().GetProperty("JetStream").GetValue(spray);
        var surface=wake.GetType().GetMethod("SurfaceAt");
        object[] probe={target,0f};
        Check((bool)surface.Invoke(wake,probe),"Missing water at the impact gauge.");
        float baseline=(float)probe[1],gauge=0,settled=0;
        var peak=new float[5];
        var dip=new float[5];
        var average=new double[5];
        var samples=new int[5];
        double onLand=0;
        const int fps=30, stop=3*fps;
        const double expected=2.4*(3-.11);
        int frame=-10, landed=-1, near=-1, far=-1;
        float mound=0, outer=0, final=0, ripples=0, lateMaximum=0, lateMinimum=0;
        double total=0,error=0;
        var capture=Time.captureDeltaTime;
        var old=Keyboard.current;
        var keyboard=InputSystem.AddDevice<Keyboard>();
        bool done=false;
        Exception failure=null;
        var start=Time.realtimeSinceStartup;
        void Input()
        {
            if (done || InputState.currentUpdateType!=InputUpdateType.Dynamic) return;
            try
            {
                InputSystem.QueueStateEvent(keyboard,frame==0 ? new KeyboardState(Key.Digit2) :
                    frame==stop ? new KeyboardState(Key.Numpad2) : new KeyboardState());
                // The first spray can briefly displace more than it
                // delivers. Use actual contact, independent of net volume.
                if (landed<0 && (bool)Read(jet,"hittingWater")) landed=frame;
                Check((bool)surface.Invoke(wake,probe),"Lost the impact gauge.");
                settled=(float)probe[1]-baseline;
                gauge=Max(gauge,settled);
                if (frame%3==0)
                {
                    total=0;
                    float inside=0;
                    for (int i=0;i<mass.Length;i++)
                    {
                        total+=mass[i]*river.spacing*river.spacing;
                        var p=nodes[i];
                        float d=p.x*p.x+(p.z+11)*(p.z+11);
                        float h=(float)mass[i];
                        if (frame>=stop+fps*10)
                        {
                            lateMaximum=Max(lateMaximum,h);
                            lateMinimum=Min(lateMinimum,h);
                        }
                        if (d<2.25f) inside=Max(inside,h);
                        if (d>9 && d<16)
                        {
                            outer=Max(outer,h);
                            if (far<0 && h>.004f) far=frame;
                        }
                    }
                    error=Math.Max(error,Math.Abs(total-river.AddedVolume));
                    if (near<0 && inside>.004f) near=frame;
                    mound=Max(mound,inside);
                    final=inside;
                }
                if (frame>10 && frame<=stop+4*fps && frame%3==0)
                {
                    renderer.GetPropertyBlock(block);
                    var texture=block.GetTexture("_BasinState") as Texture2D;
                    var w=block.GetVector("_BasinWindow");
                    if (texture && w.z>0)
                    {
                        // Sample the fine surface in metres at fixed radii.
                        // Raw heights in the solver are limited before rendering.
                        for (int r=0;r<peak.Length;r++)
                        for (int k=0;k<24;k++)
                        {
                            float a=k*PI/12;
                            float x=target.x+(r*1.5f+.39f)*Cos(a);
                            float z=target.z+(r*1.5f+.39f)*Sin(a);
                            float h=texture.GetPixelBilinear(.5f+w.w+(x-w.x)*w.z,.5f+w.w+(z-w.y)*w.z).r;
                            float scale=h<0 ? 6.49f : 3.33f;
                            h/=Sqrt(1+scale*scale*h*h);
                            peak[r]=Max(peak[r],h);
                            dip[r]=Min(dip[r],h);
                            ripples=Max(ripples,Abs(h));
                            if (frame>=fps && frame<stop+2*fps)
                            {
                                average[r]+=Abs(h);
                                samples[r]++;
                            }
                        }
                    }
                }
                if (frame==stop+fps*12 && film.enabled)
                {
                    mesh.GetUVs(0,stream);
                    for (int i=0;i<mesh.GetSubMesh(0).vertexCount;i++) onLand+=stream[i].z*.0625;
                }
                done=++frame>stop+fps*12;
            }
            catch (Exception e) { done=true; failure=e; }
        }

        try
        {
            Time.captureDeltaTime=1f/fps;
            keyboard.MakeCurrent();
            InputSystem.onBeforeUpdate+=Input;
            while (!done && Time.realtimeSinceStartup-start<100) await Task.Yield();
            if (failure!=null) throw failure;
            string sample=$"impact frame {landed}, centre {near}, 3m {far}, peak {mound:F4} m, "+
                $"outer {outer:F4} m, settled {final:F4} m, fine excursion {ripples:F4} m, "+
                $"full gauge {gauge:F4} to {settled:F4} m, "+
                $"late range [{lateMinimum:F4},{lateMaximum:F4}], lake {total:F6} plus {onLand:F6} m³ of {expected:F6} m³, ledger error {error:E2} m³.";
            for(int i=0;i<peak.Length;i++)
                sample+=$" At {i*1.5f+.39f:F2} m [{dip[i]:F4},{peak[i]:F4}] mean |h| {average[i]/Max(1,samples[i]):F4}.";
            Check(done && landed>3 && near>=landed && far>near && mound>.08f &&
                  lateMaximum<.045f && lateMinimum>-.13f && final<mound*.2f && ripples>.008f &&
                  gauge>.08f && Abs(settled)<.04f && peak[2]>.004f && dip[2]<-.003f &&
                  Math.Abs(total+onLand-expected)<.001 && error<.00001,sample);
            return sample;
        }
        finally
        {
            InputSystem.onBeforeUpdate-=Input;
            Time.captureDeltaTime=capture;
            InputSystem.RemoveDevice(keyboard);
            if (old!=null) old.MakeCurrent();
        }
    }

    // Controlled flux into one shallow shore node on a fresh scene. This
    // isolates overtopping and return flow from character orientation.
    // Invoke VerifyLake.Spill with --args '[30]' (or 15, 60, 120).
    public static async Task<string> Spill(int fps=30)
    {
        var river=UnityEngine.Object.FindAnyObjectByType<ValleyRiver>();
        Check(Application.isPlaying && river && river.gameObject.scene.name=="RunoffValidation" &&
              river.AddedVolume==0,"Use a fresh Play session in RunoffValidation.");
        Check(fps>=15 && fps<=120 && fps%3==0,"Expected a multiple of three from 15 to 120 Hz.");
        var owner=Read(river,"runoff");
        var wake=Read(river,"wake");
        var pour=wake.GetType().GetMethod("Pour");
        var prop=owner.GetType().GetProperty("ReturnedToLand");
        var flow=Read(river,"flow");
        var mass=(NativeArray<double>)Read(flow,"pulse");
        var pending=(NativeArray<double>)Read(flow,"inflow");
        var renderer=river.transform.Find("Hillside water").GetComponent<MeshRenderer>();
        var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;
        Check(!renderer.enabled,"Start with a dry bank.");
        double out0=(double)prop.GetValue(owner);
        var center=river.transform.TransformPoint(new Vector3(15,.143f,0));
        var dry=river.transform.TransformPoint(new Vector3(15.75f,.218f,0));
        var heading=river.transform.TransformVector(new Vector3(12,-44,0));
        float capture=Time.captureDeltaTime, start=Time.realtimeSinceStartup;
        var uv=new System.Collections.Generic.List<Vector4>();
        int frame=0;
        double wet=0,lake=0,peak=0,err=0,tail=0;
        float high=0,raised=0;
        object[] args={center,Vector3.up,heading,2.4/fps,.66f};
        bool done=false;
        Exception fault=null;

        void Frame()
        {
            if (done || InputState.currentUpdateType!=InputUpdateType.Dynamic) return;
            try
            {
                if (frame%3==0 && frame>=3)
                {
                    double stored=0,delayed=0;
                    for (int i=0;i<mass.Length;i++) { stored+=mass[i]*.5625; delayed+=pending[i]; }
                    wet=0;
                    if(renderer.enabled)
                    {
                        mesh.GetUVs(0,uv);
                        int n=mesh.GetSubMesh(0).vertexCount;
                        for (int i=0;i<n;i++) wet+=uv[i].z*.0625;
                    }
                    peak=Math.Max(peak,wet);
                    if(river.SampleWater(center,out float y,out var current)) high=Math.Max(high,y-center.y);
                    if(river.SampleWater(dry,out float surface,out current)) raised=Math.Max(raised,surface-dry.y);
                    double expected=2.4*Math.Min(4.0,(double)frame/fps);
                    lake=river.AddedVolume;
                    err=Math.Max(err,Math.Abs(stored-lake));
                    tail=Math.Abs(expected-(stored+delayed+wet));
                }
                if(frame<4*fps) pour.Invoke(wake,args);
                done=++frame>16*fps;
            }
            catch(Exception e) {fault=e;done=true;}
        }
        try
        {
            Time.captureDeltaTime=1f/fps;
            InputSystem.onBeforeUpdate+=Frame;
            while (!done && Time.realtimeSinceStartup-start<110) await Task.Yield();
            if(fault!=null)throw fault;
            double spill=(double)prop.GetValue(owner)-out0;
            string report=$"Injected 9.6 m³ at {fps} fps, lake {lake:F5} m³ plus {wet:F5} m³ on land. "+
                $"Maximum head {high:F3} m, bank depth {raised:F3} m, cumulative spill {spill:F4} m³. "+
                $"Peak on land {peak:F4} m³. Total error {tail:E3} m³, lake ledger error {err:E3} m³.";
            Check(done && spill>0 && raised>.03f && peak>.1 && wet<peak*.25 &&
                  tail<.002 && err<.00001,report);
            return report;
        }
        finally
        {
            InputSystem.onBeforeUpdate-=Frame;
            Time.captureDeltaTime=capture;
        }
    }
}
