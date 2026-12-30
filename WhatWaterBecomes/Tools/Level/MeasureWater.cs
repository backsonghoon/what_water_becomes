// Unity Pipeline on a fresh RunoffValidation copy in Play Mode.
// script run --file Tools/Level/MeasureWater.cs --entry MeasureWater.Main -- --timeout 150
using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using WhatWaterBecomes;
using Object = UnityEngine.Object;

// Fix the simulated interval for a repeatable route. Measure real elapsed
// time between input updates, including rendering, scheduling and Editor work.
public static class MeasureWater
{
    const int Idle = 240, Jet = 420, Move = 720, Tail = 180;
    const int Total = Idle+Jet+Move+Tail;
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

    static KeyboardState Input(int frame)
    {
        if (frame==Idle) return new KeyboardState(Key.Digit2);
        if (frame==Idle+Jet+Move) return new KeyboardState(Key.Numpad2);
        if (frame<Idle+Jet || frame>=Idle+Jet+Move) return default;
        int t = frame-Idle-Jet;
        int leg = t/240+(t%240<120 ? 0:1);
        Key direction = leg==0 ? Key.W : leg==1 ? Key.D : leg==2 ? Key.S : Key.A;
        int offset = t%240;
        if (offset==25 || offset==151) return new KeyboardState(direction,Key.Space);
        if (offset==73 || offset==182) return new KeyboardState(direction,Key.LeftShift);
        if (offset==114 || offset==209) return new KeyboardState(direction,Key.Digit1);
        return new KeyboardState(direction);
    }

    static string Stats(string phase,double[] times,int start,int count)
    {
        var values = new double[count];
        Array.Copy(times,start,values,0,count);
        Array.Sort(values);
        double Percentile(double p) => values[(int)((count-1)*p)];
        int late = 0, slow = 0;
        foreach (double ms in values)
        {
            if (ms>1000.0/60) late++;
            if (ms>1000.0/30) slow++;
        }
        return $"{phase}  n={count}  median={Percentile(.5):F3} ms  p95={Percentile(.95):F3} ms  " +
               $"p99={Percentile(.99):F3} ms  max={values[count-1]:F3} ms  over 16.67 ms={late}  over 33.33 ms={slow}\n";
    }

    public static async Task<string> Main()
    {
        var player = Object.FindAnyObjectByType<WaterPlayer>();
        var river = Object.FindAnyObjectByType<ValleyRiver>();
        var morph = Object.FindAnyObjectByType<WaterMorph>();
        if (!Application.isPlaying || !player || !river || !morph || river.AddedVolume!=0 ||
            UnityEngine.SceneManagement.SceneManager.sceneCount!=1 || river.gameObject.scene.name!="RunoffValidation" ||
            player.gameObject.scene!=river.gameObject.scene || morph.gameObject.scene!=river.gameObject.scene)
            throw new InvalidOperationException("Start a fresh RunoffValidation copy in Play Mode.");

        var spray = typeof(WaterMorph).GetField("spray",Fields).GetValue(morph);
        var randomField = spray.GetType().GetField("random",Fields);
        var originalRandom = randomField.GetValue(spray);
        var jet = spray.GetType().GetProperty("JetStream").GetValue(spray);
        var firing = jet.GetType().GetProperty("Firing");
        var inputs = new KeyboardState[Total];
        for (int i=0;i<Total;i++) inputs[i] = Input(i);
        var times = new double[Total];
        var start = player.transform.position;
        var previous = Keyboard.current;
        var capture = Time.captureDeltaTime;
        int frame = -150, lastFrame = -1, airborne = 0;
        long last = 0;
        bool fired = false, done = false;
        Exception failure = null;
        var keyboard = InputSystem.AddDevice<Keyboard>();

        void Tick()
        {
            if (done || InputState.currentUpdateType!=InputUpdateType.Dynamic) return;
            try
            {
                long now = Stopwatch.GetTimestamp();
                if (frame>0)
                {
                    if (Time.frameCount!=lastFrame+1)
                        throw new InvalidOperationException("Input updates did not match rendered frames.");
                    times[frame-1] = (now-last)*(1000.0/Stopwatch.Frequency);
                    if (player.JumpProgress>=0 && player.JumpProgress<1) airborne++;
                }
                last = now;
                lastFrame = Time.frameCount;
                if (frame==Idle+Jet) fired = (bool)firing.GetValue(jet) && river.AddedVolume>10;
                if (frame==Total) { done = true; return; }
                InputSystem.QueueStateEvent(keyboard,frame<0 ? default : inputs[frame]);
                frame++;
            }
            catch (Exception e) { failure = e; done = true; }
        }

        try
        {
            randomField.SetValue(spray,new System.Random(291217));
            Time.captureDeltaTime = 1f/60;
            keyboard.MakeCurrent();
            InputSystem.onBeforeUpdate += Tick;
            double begin = Time.realtimeSinceStartupAsDouble;
            while (!done && Time.realtimeSinceStartupAsDouble-begin<125) await Task.Yield();
            if (failure!=null) throw failure;
            if (!done || !fired || (bool)firing.GetValue(jet) || airborne<5 ||
                Vector3.Distance(start,player.transform.position)<3)
                throw new InvalidOperationException("The water and movement sequence did not complete.");

            return $"{Screen.width}x{Screen.height}  Profiler={UnityEngine.Profiling.Profiler.enabled}  " +
                   $"travel={Vector3.Distance(start,player.transform.position):F2} m\n" +
                   Stats("Idle",times,0,Idle)+Stats("Jet",times,Idle,Jet)+
                   Stats("Movement and jet",times,Idle+Jet,Move)+Stats("Runoff",times,Idle+Jet+Move,Tail)+
                   Stats("Overall",times,0,Total);
        }
        finally
        {
            InputSystem.onBeforeUpdate -= Tick;
            Time.captureDeltaTime = capture;
            InputSystem.RemoveDevice(keyboard);
            if (previous!=null) previous.MakeCurrent();
            randomField.SetValue(spray,originalRandom);
        }
    }
}
