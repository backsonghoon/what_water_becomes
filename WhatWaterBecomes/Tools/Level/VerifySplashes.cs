// Unity Pipeline on a temporary DryCourtValidation copy in Play Mode.
// script run --file Tools/Level/VerifySplashes.cs --entry VerifySplashes.Main --args '[60]' -- --timeout 180
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using WhatWaterBecomes;
using Object = UnityEngine.Object;

public static class VerifySplashes
{
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static object Field(object item,string name) => item.GetType().GetField(name,Fields).GetValue(item);
    static object Property(object item,string name) => item.GetType().GetProperty(name,Fields).GetValue(item);

    static void Check(bool ok,string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    public static async Task<string> Main(int fps)
    {
        var player = Object.FindAnyObjectByType<WaterPlayer>();
        var morph = Object.FindAnyObjectByType<WaterMorph>();
        Check(Application.isPlaying && player && morph && UnityEngine.SceneManagement.SceneManager.sceneCount==1 &&
              player.gameObject.scene.name=="DryCourtValidation" && morph.gameObject.scene==player.gameObject.scene,
              "Run only on a temporary DryCourtValidation copy of InGameScene.");
        Check(fps>=15 && fps<=120,"Use 15 to 120 frames per second.");
        var land = (Transform)Field(player,"course");
        var motor = player.GetComponent<CharacterController>();
        var spray = (Component)Field(morph,"spray");
        var jet = Property(spray,"JetStream");
        var wake = spray.transform.Find("Bow wake").GetComponent<MeshRenderer>();
        var mesh = wake.GetComponent<MeshFilter>().sharedMesh;
        var landing = spray.transform.Find("Landing surge").GetComponent<MeshRenderer>();
        var joints = (Array)Field(Field(morph,"contact"),"joints");
        var planted = new bool[joints.Length];
        var vertices = new List<Vector3>();
        var signal = new List<Vector2>();
        var hits = new RaycastHit[8];
        var audio = (AudioSource)Field(player,"splashes");
        GameObject wall = null;
        bool done = false, jumped = false, landed = false, dashed = false, splashSound = false;
        float peak = 0, hollow = 0, left = 0, right = 0, clearance = 10, speed = 0;
        int steps = 0, beads = 0, samples = 0, maxVerts = 0;
        int connected = 0, splitting = 0;
        float contactAge = 0;
        var falls = new float[3];
        var marks = new int[3];
        var runs = new int[3];
        var delays = new float[3];
        var tails = new float[3];
        Keyboard keyboard = null;
        int frame = -fps;
        Exception failure = null;

        void Place(float x,float z,float bearing)
        {
            player.enabled = motor.enabled = false;
            try
            {
                var sky = land.TransformPoint(new Vector3(x,85,z));
                Check(Physics.Raycast(sky,Vector3.down,out var hit,110) && hit.collider is MeshCollider,"Missing terrain.");
                player.transform.SetPositionAndRotation(hit.point+.22f*Vector3.up,
                    land.rotation*Quaternion.Euler(0,bearing,0));
            }
            finally { motor.enabled = player.enabled = true; }
            Physics.SyncTransforms();
            motor.Move(Vector3.down*.72f);
        }

        void SampleWave(bool walking)
        {
            if (!wake.enabled) return;
            mesh.GetVertices(vertices);
            mesh.GetUVs(0,signal);
            Check(vertices.Count>0 && signal.Count==vertices.Count && mesh.GetIndexCount(0)>0,"Empty wave mesh.");
            maxVerts = Mathf.Max(maxVerts,vertices.Count);
            var bounds = mesh.bounds;
            bounds.Expand(.002f);
            for (int i=0;i<vertices.Count;i+=37)
            {
                Check(bounds.Contains(vertices[i]),"Culling bounds miss a visible crest at "+frame);
                var p = wake.transform.TransformPoint(vertices[i]);
                float h = signal[i].x;
                Check(Mathf.Abs(h)<.3f && signal[i].y>=0 && signal[i].y<=1,"Invalid wave signal.");
                peak = Mathf.Max(peak,h);
                hollow = Mathf.Min(hollow,h);
                if (walking)
                {
                    float x = Vector3.Dot(p-player.transform.position,player.transform.right);
                    if (x<-.32f) left = Mathf.Max(left,h);
                    if (x>.32f) right = Mathf.Max(right,h);
                }
                int count = Physics.RaycastNonAlloc(p+3*Vector3.up,Vector3.down,hits,6);
                for (int j=0;j<count;j++)
                {
                    if (hits[j].collider is not MeshCollider) continue;
                    float gap = p.y-hits[j].point.y-Mathf.Max(0,h);
                    clearance = Mathf.Min(clearance,gap);
                    samples++;
                }
            }
        }

        void SampleDash()
        {
            // Count only the moving bridges between successive drops. The
            // launch ring and the braking burst also emit ordinary strands.
            var strands = (Array)Field(spray,"strands");
            int count = (int)Field(spray,"strandCount");
            int intact = 0, split = 0;
            for (int i=0;i<count;i++)
            {
                var s = strands.GetValue(i);
                if (!(bool)Property(s,"JoinsDrops")) continue;
                float t = (float)Field(s,"age")/(float)Field(s,"life");
                if (t<=0 || t>=.93f) continue;
                if (t<(float)Field(s,"cut")) intact++;
                else split++;
            }
            connected = Mathf.Max(connected,intact);
            splitting = Mathf.Max(splitting,split);
        }

        void CheckRest()
        {
            Check(!(bool)Property(jet,"Firing") && !(bool)Property(jet,"Draining") &&
                  Shader.GetGlobalInt("_JetMarkCount")==0 && Shader.GetGlobalInt("_JetShadowCount")==0,
                  "Jet, shadow or contact marks left behind at "+frame);
            foreach (var display in spray.GetComponentsInChildren<MeshRenderer>())
                Check(!display.enabled,"Persistent effect at rest: "+display.name+" at "+frame);
        }

        void InspectShot(int shot,int t)
        {
            if (shot==0 && t>=fps && t<4*fps)
            {
                // The nozzle straddles a tile seam here. Alternating hit
                // colliders must not restart the fan or the first ripple.
                float age = (float)Field(Field(jet,"surface"),"contactTime");
                Check(age>=contactAge,"Stationary impact restarted on a mesh seam.");
                contactAge = age;
            }
            int count = Shader.GetGlobalInt("_JetMarkCount");
            Check(count>=0 && count<=16,"Unbounded jet marks.");
            if (t==2*fps)
            {
                Check((bool)Property(jet,"Firing") && (float)Property(jet,"Open")>.9f &&
                      spray.transform.Find("Mouth jet").GetComponent<MeshRenderer>().enabled,"No mouth jet.");
                var flight = Field(jet,"flight");
                var rows = (Array)Field(flight,"rows");
                int rowCount = (int)Property(flight,"Count");
                int shadows = Shader.GetGlobalInt("_JetShadowCount");
                Check(shadows>=2 && shadows==Math.Min(9,rowCount),"Missing or unbounded jet shadow.");
                var path = Shader.GetGlobalVectorArray("_JetShadowPath");
                for (int j=0;j<shadows;j++)
                {
                    int index = j*(rowCount-1)/(shadows-1);
                    var spine = (Vector3)Field(rows.GetValue(index),"spine");
                    Check(Vector3.Distance(spine,path[j])<.001f,"Shadow left the rendered jet.");
                }
                var hit = (RaycastHit)Property(flight,"Hit");
                Check(shot==1 ? hit.collider==wall.GetComponent<BoxCollider>() : hit.collider is MeshCollider,
                      "Jet did not stop on the intended surface at "+frame);
                Check(shot==1 || wake.enabled,"No ground impact ripple.");
            }
            if (count==0) return;
            marks[shot] = Mathf.Max(marks[shot],count);
            runs[shot] = Mathf.Max(runs[shot],(int)Field(spray,"runCount"));
            var points = Shader.GetGlobalVectorArray("_JetMarkPoints");
            var normals = Shader.GetGlobalVectorArray("_JetMarkNormals");
            for (int i=0;i<count;i++)
            {
                Check(points[i].w>=0 && points[i].w<1,"Invalid contact age.");
                if (i>0) Check(points[i-1].w>=points[i].w,"A contact was rejuvenated.");
                if (shot==1 && normals[i].y<.45f)
                {
                    float plane = Vector3.Dot((Vector3)points[i]-wall.transform.position,wall.transform.forward);
                    Check(Mathf.Abs(plane+.2f)<.005f,"Contact passed through or floated off the wall.");
                }
            }
            if (t>=fps && t<4*fps && count>=6)
                falls[shot] = Mathf.Max(falls[shot],points[count-1].y-points[0].y);
            if (t>=4*fps)
            {
                delays[shot] = (t-4*fps)/(float)fps;
                tails[shot] = Mathf.Max(tails[shot],points[0].w);
            }
        }

        void Tick()
        {
            if (done || InputState.currentUpdateType!=InputUpdateType.Dynamic) return;
            try
            {
                KeyboardState keys = default;
                if (frame==-fps) Place(0,0,0);
                if (frame==0) CheckRest();
                if (frame>=0 && frame<3*fps) keys = new KeyboardState(Key.W);
                if (frame>0 && frame<3*fps)
                {
                    speed = Mathf.Max(speed,((Vector3)Property(player,"Velocity")).magnitude);
                    beads = Mathf.Max(beads,(int)Field(spray,"dropCount"));
                    splashSound |= audio && audio.isPlaying;
                    for (int i=0;i<joints.Length;i++)
                    {
                        var j = joints.GetValue(i);
                        if (!(bool)Field(j,"foot")) continue;
                        bool contact = (bool)Field(j,"planted");
                        if (contact && !planted[i] && frame>1) steps++;
                        planted[i] = contact;
                    }
                }
                if (frame==4*fps) keys = new KeyboardState(Key.Space);
                if (frame==6*fps) keys = new KeyboardState(Key.LeftShift,Key.W);
                jumped |= player.JumpProgress>=0 && player.JumpProgress<1;
                landed |= jumped && landing.enabled;
                dashed |= (bool)Property(player,"DashStarted");
                if (frame>6*fps && frame<=7*fps) SampleDash();
                if (frame>0 && frame%Mathf.Max(1,fps/5)==0) SampleWave(frame<3*fps);

                // Flat ground, a vertical wall, then a natural downhill slope.
                if (frame>=12*fps)
                {
                    int shot = (frame/fps-12)/10;
                    if (shot==3) { CheckRest(); done=true; return; }
                    int t = frame-(12+10*shot)*fps;
                    if (t==0)
                    {
                        CheckRest();
                        // The eastern bank moved from x=38 to x=57 with the wider court.
                        if (shot==2) { wall.SetActive(false); Place(57,0,270); }
                        else Place(0,0,180);
                        if (shot==1)
                        {
                            wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                            wall.name = "Temporary impact wall";
                            wall.transform.SetPositionAndRotation(player.transform.position+
                                player.transform.forward*6+Vector3.up*5,player.transform.rotation);
                            wall.transform.localScale = new Vector3(14,12,.4f);
                            wall.GetComponent<MeshRenderer>().sharedMaterial =
                                UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/BlockGrid.mat");
                            Physics.SyncTransforms();
                        }
                        keys = new KeyboardState(Key.Digit2);
                    }
                    if (t==4*fps) keys = new KeyboardState(Key.Numpad2);
                    InspectShot(shot,t);
                }
                InputSystem.QueueStateEvent(keyboard,keys);
                frame++;
            }
            catch (Exception e) { failure=e; done=true; }
        }

        var previous = Keyboard.current;
        var capture = Time.captureDeltaTime;
        try
        {
            keyboard = InputSystem.AddDevice<Keyboard>();
            Time.captureDeltaTime = 1f/fps;
            keyboard.MakeCurrent();
            InputSystem.onBeforeUpdate += Tick;
            double start = Time.realtimeSinceStartupAsDouble;
            while (!done && Time.realtimeSinceStartupAsDouble-start<150) await Task.Yield();
            if (failure!=null) throw failure;
            Check(done,"Replay timed out at "+frame);
            string result = $"{fps} Hz, speed {speed:F2}, footfalls {steps}, audio {splashSound}, beads {beads}, "+
                $"peak intact/splitting dash bridges {connected}/{splitting}, "+
                $"jump/land/dash {jumped}/{landed}/{dashed}, wake L/R {left:F3}/{right:F3}, "+
                $"wave {hollow:F3}..{peak:F3}, min offset {clearance:F4} m ({samples} points, peak {maxVerts} verts)";
            for (int i=0;i<3;i++)
                result += $"\nShot {i} marks {marks[i]}, runs {runs[i]}, fall {falls[i]:F3} m, "+
                          $"fade {delays[i]:F3} s, oldest {tails[i]:P1}";
            Check(speed>6.8f && steps>=3 && beads>0 && jumped && landed && dashed,
                  "Missing locomotion or spray. "+result);
            Check(connected>=3 && splitting>0,"Missing dash stream or breakup. "+result);
            Check(left>.012f && right>.012f && peak>.025f && hollow<-.005f &&
                  samples>500 && Mathf.Abs(clearance-.011f)<.003f,"Missing or detached waves. "+result);
            Check(falls[0]<.055f && falls[1]>2 && falls[2]>.15f && runs[1]>0 && runs[2]>0,
                  "Missing gravity response. "+result);
            for (int i=0;i<3;i++)
                Check(marks[i]>=6 && delays[i]>1.15f && delays[i]<1.6f && tails[i]>.92f,
                      "Missing fade or accumulated water. "+result);
            return result;
        }
        finally
        {
            InputSystem.onBeforeUpdate -= Tick;
            Time.captureDeltaTime = capture;
            if (keyboard!=null) InputSystem.RemoveDevice(keyboard);
            if (previous!=null) previous.MakeCurrent();
            if (wall) Object.Destroy(wall);
        }
    }
}
