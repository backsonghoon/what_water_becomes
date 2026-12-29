// Run only in a fresh Play session on a temporary copy of InGameScene
// named RunoffValidation. This moves the actor and adds real water.
// script run --file Tools/Level/VerifyRunoff.cs --entry VerifyRunoff.Main -- --timeout 120
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using WhatWaterBecomes;

public static class VerifyRunoff
{
    static void Check(bool condition,string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    public static async Task<string> Main()
    {
        var river = UnityEngine.Object.FindAnyObjectByType<ValleyRiver>();
        var player = UnityEngine.Object.FindAnyObjectByType<WaterPlayer>();
        Check(Application.isPlaying && river && player && river.gameObject.scene.name=="RunoffValidation",
              "Start Play Mode on a temporary RunoffValidation copy of InGameScene.");
        var sheet = river.transform.Find("Hillside water").GetComponent<MeshRenderer>();
        var mesh = sheet.GetComponent<MeshFilter>().sharedMesh;
        Check(!sheet.enabled && river.AddedVolume==0,"Restart the validation scene before each run.");
        var handoff = new MaterialPropertyBlock();
        var vertices = new List<Vector3>();
        var stream = new List<Vector4>();
        const int fps = 30, stop = 2*fps;
        const double expected = 2.4*(2-.11), stored = 2.4*(3-.11);
        const int drain = stop+40*fps, second = drain+12, stand = second+30*fps, jump = stand+12;
        const float x = 47.25f, z = 64.5f;
        float filled = 0, lowest = float.MaxValue, rebound = 0, peakFoam = 0;
        double pond = 0, after = 0;
        bool jumped = false, landed = false;
        int frame = -12, first = -1, last = -1;
        float high = float.MinValue, low = float.MaxValue;
        double previous = 0, early = 0;
        bool done = false;
        Exception failure = null;
        var start = Time.realtimeSinceStartup;
        var old = Keyboard.current;
        var keyboard = InputSystem.AddDevice<Keyboard>();
        var capture = Time.captureDeltaTime;

        void Place(float east,float north)
        {
            var site = river.transform.TransformPoint(new Vector3(east,85,north));
            Check(Physics.Raycast(site,Vector3.down,out var hit,100),"Missing mountain.");
            var motor = player.GetComponent<CharacterController>();
            player.enabled = false;
            motor.enabled = false;
            player.transform.SetPositionAndRotation(hit.point+.22f*Vector3.up,
                river.transform.rotation*Quaternion.Euler(0,180,0));
            motor.enabled = true;
            player.enabled = true;
            Physics.SyncTransforms();
            motor.Move(Vector3.down*.72f);
        }

        // Reconstruct the stored volume from the mesh sent to the GPU.
        // Each wet column has one shared vertex. Ignore vertical waterfall
        // strips and allow for film below the mesh's draw threshold.
        var normals = new List<Vector3>();
        float Pool(out double volume,out float foam)
        {
            Check(sheet.enabled,"The new pool disappeared.");
            int n = mesh.GetSubMesh(0).vertexCount;
            mesh.GetVertices(vertices);
            mesh.GetNormals(normals);
            mesh.GetUVs(0,stream);
            float depth = 0;
            foam = 0;
            volume = 0;
            double dx = river.spacing/3;
            for (int i=0;i<n;i++)
            {
                if (normals[i].y<=0) continue;
                volume += stream[i].z*dx*dx;
                var p = vertices[i];
                float r2 = (p.x-x)*(p.x-x)+(p.z-z)*(p.z-z);
                if (r2<.01f) depth = stream[i].z;
                if (r2<1) foam = Mathf.Max(foam,stream[i].w);
            }
            return depth;
        }

        void Input()
        {
            if (done || InputState.currentUpdateType!=InputUpdateType.Dynamic) return;
            try
            {
                if (frame==-12) Place(31,27);
                // Aim the second jet down a different slope above a closed
                // depression, then jump in and walk out of that same water.
                if (frame==drain) Place(60,81);
                if (frame==stand)
                {
                    filled = Pool(out pond,out _);
                    Place(x,z);
                }
                int age = frame-jump;
                if (frame==0 || frame==second)
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Digit2));
                else if (frame==stop || frame==second+3*fps)
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Numpad2));
                else if (age==0) InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Space));
                else if (age>=75 && age<94) InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.W));
                else InputSystem.QueueStateEvent(keyboard,new KeyboardState());

                Check(river.AddedVolume>=previous && river.AddedVolume<expected+.001,"River gained or lost unaccounted water.");
                previous = river.AddedVolume;
                if (frame==stop) early = previous;
                if (frame>=jump)
                {
                    jumped |= player.JumpProgress>0 && player.JumpProgress<1;
                    landed |= jumped && player.LandingAge>=0;
                    if (landed && age<45)
                    {
                        lowest = Mathf.Min(lowest,Pool(out _,out float foam));
                        peakFoam = Mathf.Max(foam,peakFoam);
                    }
                    if (age==185) rebound = Pool(out after,out _);
                }
                if (frame<drain && sheet.enabled)
                {
                    if (first<0) first = frame;
                    last = frame;
                    if (frame%6==0)
                    {
                        int n = mesh.GetSubMesh(0).vertexCount;
                        mesh.GetVertices(vertices);
                        mesh.GetUVs(0,stream);
                        for (int i=0;i<n;i++)
                        {
                            var p = vertices[i];
                            Check(float.IsFinite(p.sqrMagnitude) && float.IsFinite(stream[i].sqrMagnitude) &&
                                  stream[i].z>=0 && mesh.bounds.Contains(p),"Invalid water vertex.");
                            if (stream[i].z<.01f) continue;
                            if (frame<=stop) high = Mathf.Max(high,p.y);
                            if (frame>stop) low = Mathf.Min(low,p.y);
                        }
                    }
                }
                done = ++frame>jump+185;
            }
            catch (Exception e) { failure=e; done=true; }
        }

        try
        {
            Time.captureDeltaTime = 1f/fps;
            keyboard.MakeCurrent();
            InputSystem.onBeforeUpdate += Input;
            while (!done && Time.realtimeSinceStartup-start<90) await Task.Yield();
            if (failure!=null) throw failure;
            Check(done,"The game stopped advancing.");
            Check(first>3 && first<fps && last>stop+fps,"Missing impact delay or tail after stopping.");
            Check(high>7 && low<.6f && early<expected*.15,"The water bypassed the hillside.");
            Check(Math.Abs(previous-expected)<.01,"The delivered volume did not reach the river.");
            Check(Math.Abs(pond-stored)<.05 && Math.Abs(after-stored)<.05,"Pool volume changed.");
            Check(jumped && landed && filled>.32f && lowest<.65f*filled && peakFoam>.25f &&
                  rebound>.8f*filled,"Expected a splash, displacement and recovery.");
            river.GetComponent<MeshRenderer>().GetPropertyBlock(handoff);
            var state = handoff.GetTexture("_RiverState") as Texture2D;
            Check(state && state.isReadable && sheet.sharedMaterial.shader.isSupported,"Missing water shader or state.");
            return $"Runoff frames {first}..{last}, surface {high:F2} to {low:F2} m, " +
                   $"river {early:F5} m³ at shutoff, {previous:F5}/{expected:F5} m³ after drainage. " +
                   $"Pool {pond:F3} to {after:F3} m³, centre {filled:F3} to {lowest:F3} to {rebound:F3} m, foam {peakFoam:F2}.";
        }
        finally
        {
            InputSystem.onBeforeUpdate -= Input;
            Time.captureDeltaTime = capture;
            InputSystem.RemoveDevice(keyboard);
            if (old!=null) old.MakeCurrent();
        }
    }
}
