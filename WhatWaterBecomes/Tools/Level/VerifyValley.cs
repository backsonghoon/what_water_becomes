// Unity Pipeline, in Play Mode after the scene has advanced for at least a second:
// script run --file Tools/Level/VerifyValley.cs --entry VerifyValley.Main
// This test reads the solved field uploaded to the renderer and the actual
// collision geometry. It never moves the character, edits assets or saves.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhatWaterBecomes;
using static UnityEngine.Mathf;

public static class VerifyValley
{
    static void Check(bool ok,string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    static Vector2Int Key(Vector3 p,float dx) =>
        new Vector2Int(RoundToInt(p.x/dx),RoundToInt(p.z/dx));

    public static string Main()
    {
        Check(Application.isPlaying && Time.timeSinceLevelLoad>1,"Wait for the river to initialise in Play Mode.");
        var river=UnityEngine.Object.FindAnyObjectByType<ValleyRiver>();
        var player=UnityEngine.Object.FindAnyObjectByType<WaterPlayer>();
        Check(river && player && river.creek && river.foamMaterial,"Missing river, audio or surface foam.");
        CheckScenery(river);
        var mesh=river.Channel;
        var positions=mesh.vertices;
        var detail=new List<Vector4>();
        mesh.GetUVs(0,detail);
        float dx=river.spacing;
        var block=new MaterialPropertyBlock();
        river.GetComponent<MeshRenderer>().GetPropertyBlock(block);
        var texture=block.GetTexture("_RiverState") as Texture2D;
        Check(texture && texture.isReadable && detail.Count==positions.Length,"River texture or attributes missing.");
        var flow=texture.GetPixels();
        var wet=new Dictionary<Vector2Int,int>();
        int first=0;
        float shallowest=1,deepest=0,average=0;
        for (int i=0;i<positions.Length;i++)
        {
            Color v=flow[i];
            float speed=Sqrt(v.r*v.r+v.g*v.g);
            Check(speed<=2.72f && Abs(v.b)<.19f && v.a>=0 && v.a<=1,"Invalid solved state at "+positions[i]);
            if (v==Color.clear) continue;
            var k=Key(positions[i],dx);
            if (k==Vector2Int.zero) first=i;
            wet.Add(k,i);
            float depth=detail[i].z+v.b;
            shallowest=Min(shallowest,depth);
            deepest=Max(deepest,depth);
            average+=speed;
        }
        Check(wet.ContainsKey(Vector2Int.zero) && Abs(detail[first].z-WaterPlayer.BasinDepth)<.005f,
            "Start pool is dry or no longer ankle deep.");
        Check(shallowest>0 && deepest<=.26f && wet.Count>10000,"River depth or coverage out of range.");

        // Cross the same four shared faces as the finite-volume calculation.
        var dirs=new[]{Vector2Int.right,Vector2Int.left,Vector2Int.up,Vector2Int.down};
        var seen=new HashSet<Vector2Int>{Vector2Int.zero};
        var water=new Queue<Vector2Int>();
        water.Enqueue(Vector2Int.zero);
        while (water.Count>0)
        {
            var p=water.Dequeue();
            foreach (var d in dirs)
                if (wet.ContainsKey(p+d) && seen.Add(p+d)) water.Enqueue(p+d);
        }
        Check(seen.Min(p=>p.x)*dx< -173 && seen.Max(p=>p.x)*dx>173 &&
              seen.Min(p=>p.y)*dx< -220 && seen.Max(p=>p.y)*dx>220,"Truncated catchment.");
        Check(seen.Count==wet.Count,"Disconnected water reaches.");
        // A sloped channel must have a continuous profile, including the
        // shallow fringe. No skipped triangles or vertical surfaces.
        var tris=mesh.triangles;
        float maxStep=0;
        for (int k=0;k<tris.Length;k+=3)
        {
            var a=positions[tris[k]]; var b=positions[tris[k+1]]; var c=positions[tris[k+2]];
            float area=Vector3.Cross(b-a,c-a).y;
            Check(Abs(area-dx*dx)<.001f,"Invalid water face at "+a);
            maxStep=Max(maxStep,Max(a.y,Max(b.y,c.y))-Min(a.y,Min(b.y,c.y)));
        }
        Check(maxStep<=.30f,"Abrupt change in water level.");
        foreach (var item in wet)
        foreach (var d in dirs)
        {
            if (!wet.TryGetValue(item.Key+d,out int next)) continue;
            Check(Abs(positions[next].y-positions[item.Value].y)<=.30f,"Broken reach.");
        }
        float drop=wet.Values.Max(i=>positions[i].y)-wet.Values.Min(i=>positions[i].y);
        Check(drop>40,"Missing mountain headwaters.");
        int rapids=0,descending=0;
        foreach (var cell in wet)
        {
            var key=cell.Key;
            if (!wet.TryGetValue(key+Vector2Int.right,out int east) ||
                !wet.TryGetValue(key-Vector2Int.right,out int west) ||
                !wet.TryGetValue(key+Vector2Int.up,out int north) ||
                !wet.TryGetValue(key-Vector2Int.up,out int south)) continue;
            var fall=new Vector3(positions[west].y-positions[east].y,0,positions[south].y-positions[north].y)/(2*dx);
            if (fall.magnitude<.12f) continue;
            rapids++;
            var velocity=flow[cell.Value];
            if (Vector3.Dot(river.transform.TransformDirection(fall),new Vector3(velocity.r,0,velocity.g))>0)
                descending++;
        }
        Check(rapids>1000 && descending>.95f*rapids,"Missing or reversed rapids.");
        int routes=CheckGround(river,player.GetComponent<CharacterController>(),wet,positions,flow);
        return $"{seen.Count}/{wet.Count} connected cells, {average/wet.Count:F2} m/s mean, "+
               $"{drop:F2} m drop, {descending}/{rapids} rapids cells flowing downhill, "+
               $"{maxStep:F3} m maximum stage step. {routes} flowing sections reachable. No grass or cube obstacles.";
    }

    static void CheckScenery(ValleyRiver river)
    {
        var root=river.transform.parent;
        var land=root.Find("01 - Watershed");
        Check(land && !root.Find("02 - Rock boxes") && !root.Find("03 - Tree boxes") &&
              !GameObject.Find("Prototype Ground"),"Old blockout still present.");
        foreach (var obj in river.gameObject.scene.GetRootGameObjects())
        foreach (var filter in obj.GetComponentsInChildren<MeshFilter>(true))
            Check(filter.name!="Prototype Ground" && (!filter.sharedMesh || filter.sharedMesh.name!="Cube"),
                  "Found a hidden primitive at "+filter.name);
        Check(!root.Find("02 - Shore grass"),"Baked vegetation still present.");
        foreach (var patch in root.GetComponentsInChildren<MeshRenderer>(true))
            Check(!patch.name.StartsWith("Sedges ") && (!patch.sharedMaterial ||
                  patch.sharedMaterial.shader.name!="What Water Becomes/Shore Grass"),"Unexpected grass at "+patch.name);
        var grid=land.GetComponentInChildren<MeshRenderer>().sharedMaterial;
        Check(grid && grid.GetTexture("_BaseMap") && grid.GetTexture("_BaseMap").name=="g1630",
              "Missing prototype material.");
        var water=river.GetComponent<MeshRenderer>().sharedMaterial;
        Check(water && water.shader.isSupported && grid.shader.isSupported &&
              water.GetTexture("_WaterDetail")==grid.GetTexture("_BaseMap") &&
              water.GetTextureScale("_WaterDetail")==grid.GetTextureScale("_BaseMap"),
              "The river and banks must share the prototype grid.");
        foreach (var col in river.terrain)
            Check(col && col.sharedMesh && col.transform.parent==land &&
                  col.GetComponent<MeshFilter>().sharedMesh==col.sharedMesh &&
                  col.GetComponent<MeshRenderer>().sharedMaterial==grid,"Hidden or mismatched collision geometry.");
        Check(river.terrain.Length==96 && !root.GetComponentInChildren<BoxCollider>(true) &&
              root.GetComponentsInChildren<MeshCollider>().Length==river.terrain.Length,
              "Unexpected colliders or missing terrain.");
        Check(river.GetComponent<MeshFilter>().sharedMesh.GetSubMesh(0).vertexCount>river.Channel.vertexCount,
              "Missing close-range surface refinement.");
    }

    // Sample the full playable area, including tiles outside the stream.
    // A conservative slope and capsule flood fill checks the walk-around
    // routes. Actual dashes and jumps still need a controller replay.
    static int CheckGround(ValleyRiver river,CharacterController motor,
                           Dictionary<Vector2Int,int> wet,Vector3[] vertices,Color[] flow)
    {
        float dx=river.spacing;
        using var actor=new UnityEditor.SerializedObject(motor.GetComponent<WaterPlayer>());
        var size=actor.FindProperty("fieldSize").vector2Value;
        float inset=2*(motor.radius+.4f);
        size-=Vector2.one*inset;
        float oldArea=(265.6f-inset)*(297.6f-inset);
        Check(Abs(size.x*size.y/oldArea-2)<.00001f,"Player travel area must double after capsule clearance.");
        int nx=FloorToInt(.5f*size.x/dx),nz=FloorToInt(.5f*size.y/dx),width=2*nx+1;
        int length=width*(2*nz+1);
        int Index(int x,int z)=>(z+nz)*width+x+nx;
        var ground=new float[length];
        var pass=new bool[length];
        var seen=new bool[length];
        var hits=new RaycastHit[16];
        var obstacles=new Collider[8];
        var frame=river.transform;
        float grade=Min(motor.slopeLimit,44.5f)*Deg2Rad;
        float radius=motor.radius-.075f;
        for (int z=-nz;z<=nz;z++)
        for (int x=-nx;x<=nx;x++)
        {
            int i=Index(x,z);
            var sky=frame.TransformPoint(new Vector3(x*dx,90,z*dx));
            int n=Physics.RaycastNonAlloc(sky,Vector3.down,hits,120,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            int best=-1;
            for (int j=0;j<n;j++)
                if (hits[j].collider!=motor && (best<0 || hits[j].distance<hits[best].distance)) best=j;
            if (best<0 || hits[best].point.y<=WaterPlayer.FoundationHeight+.01f)
                throw new InvalidOperationException($"Ground gap at ({x*dx}, {z*dx}).");
            var hit=hits[best];
            ground[i]=hit.point.y;
            if (hit.normal.y<Cos(grade)) continue;
            var basePoint=hit.point+Vector3.up*(motor.radius+.3f);
            var tip=basePoint+Vector3.up*(motor.height-2*motor.radius);
            n=Physics.OverlapCapsuleNonAlloc(basePoint,tip,radius,obstacles,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            pass[i]=true;
            for (int j=0;j<n;j++)
                if (obstacles[j]!=motor) pass[i]=false;
        }
        int start=Index(0,0);
        Check(pass[start],"Spawn capsule blocked.");
        seen[start]=true;
        var queue=new Queue<int>();
        queue.Enqueue(start);
        while (queue.Count>0)
        {
            int i=queue.Dequeue();
            int x=i%width-nx,z=i/width-nz;
            for (int u=-1;u<=1;u++)
            for (int v=-1;v<=1;v++)
            {
                if (Abs(x+u)>nx || Abs(z+v)>nz) continue;
                int k=Index(x+u,z+v);
                if (seen[k] || !pass[k] || Abs(ground[k]-ground[i])>dx*(u*v==0?.90f:1.25f)) continue;
                seen[k]=true;
                queue.Enqueue(k);
            }
        }

        // Each transect has moving water and at least one patch
        // of wadeable water connected to the starting pool by a walking route.
        int reached=0;
        void Cross(bool eastWest,int metres)
        {
            float discharge=0;
            bool found=false;
            int cut=RoundToInt(metres/dx);
            int limit=eastWest ? nz:nx;
            for (int i=-limit;i<=limit;i++)
            {
                int x=eastWest ? cut:i;
                int z=eastWest ? i:cut;
                if (!wet.TryGetValue(new Vector2Int(x,z),out int k)) continue;
                var v=frame.InverseTransformDirection(new Vector3(flow[k].r,0,flow[k].g));
                discharge+=v.magnitude*dx*Max(0,vertices[k].y-ground[Index(x,z)]);
                if (seen[Index(x,z)] && Abs(ground[Index(x,z)]-vertices[k].y)<.28f) found=true;
            }
            Check(discharge>.02f && found,$"No current or walking route at {(eastWest?"x":"z")}={metres}.");
            reached++;
        }
        foreach (int z in new[]{-218,-184,-142,-115,-86,-57,-37,17,32,48,87,112,142,165,194,217}) Cross(false,z);
        foreach (int x in new[]{-165,-142,-109,-91,-48,41,72,97,110,142,165}) Cross(true,x);
        return reached;
    }
}
