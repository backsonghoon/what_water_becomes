// Unity Pipeline, in Play Mode after the scene has advanced for at least a second:
// script run --file Tools/Level/VerifyValley.cs --entry VerifyValley.Main
// Check the saved court, including hidden renderers and collision geometry,
// without moving the character, editing assets or saving the scene.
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

    public static string Main()
    {
        Check(Application.isPlaying && Time.timeSinceLevelLoad>1,"Wait for the court to initialise in Play Mode.");
        var player=UnityEngine.Object.FindAnyObjectByType<WaterPlayer>();
        Check(player,"Missing player.");
        using var actor=new UnityEditor.SerializedObject(player);
        var land=actor.FindProperty("course").objectReferenceValue as Transform;
        Check(land && land.name=="01 - Watershed" && land.parent && land.parent.name=="Tide Court",
              "Missing course frame.");
        CheckScenery(land);
        int routes=CheckGround(land,player.GetComponent<CharacterController>());
        return $"96 terrain tiles, {routes} transects reachable from spawn. No water layer or hidden obstacles.";
    }

    static void CheckScenery(Transform land)
    {
        var root=land.parent;
        Check(land && !root.Find("02 - Rock boxes") && !root.Find("03 - Tree boxes") &&
              !GameObject.Find("Prototype Ground"),"Old blockout still present.");
        foreach (var obj in land.gameObject.scene.GetRootGameObjects())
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
        var relief=grid.GetTexture("_Relief") as Texture2D;
        Check(relief && relief.name=="WaterDetail" && relief.mipmapCount>1 && !relief.isDataSRGB,
              "Missing linear, mipmapped surface data on the prototype floor.");
        Check(grid.shader.isSupported && !root.Find("Shallows") && !root.Find("Hillside water") &&
              !root.GetComponentInChildren<AudioSource>(true),"Unexpected water layer or source on the court.");
        var terrain=land.GetComponentsInChildren<MeshCollider>();
        Check(terrain.Length==96 && !root.GetComponentInChildren<BoxCollider>(true) &&
              root.GetComponentsInChildren<MeshCollider>(true).Length==terrain.Length &&
              root.GetComponentsInChildren<MeshRenderer>(true).Length==terrain.Length,
              "Unexpected surface, collider or missing terrain.");
        foreach (var col in terrain)
            Check(col && col.sharedMesh && col.transform.parent==land &&
                  col.GetComponent<MeshFilter>().sharedMesh==col.sharedMesh &&
                  col.GetComponent<MeshRenderer>().sharedMaterial==grid,"Hidden or mismatched collision geometry.");
        var assets=UnityEditor.AssetDatabase.LoadAllAssetsAtPath(
            UnityEditor.AssetDatabase.GetAssetPath(terrain[0].sharedMesh)).OfType<Mesh>().ToArray();
        Check(assets.Length==terrain.Length && assets.All(mesh=>terrain.Any(col=>col.sharedMesh==mesh)),
              "Stale meshes in the court asset.");
    }

    // A conservative slope and capsule flood fill checks walk-around routes.
    // VerifySplashes exercises actual movement, jumps and dashes separately.
    static int CheckGround(Transform frame,CharacterController motor)
    {
        float dx=WaterPlayer.GroundSpacing;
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

        // Check the old transects in both directions, including the far hills.
        int reached=0;
        void Cross(bool eastWest,int metres)
        {
            bool found=false;
            int cut=RoundToInt(metres/dx);
            int limit=eastWest ? nz:nx;
            for (int i=-limit;i<=limit;i++)
            {
                int x=eastWest ? cut:i;
                int z=eastWest ? i:cut;
                if (seen[Index(x,z)]) { found=true; break; }
            }
            Check(found,$"No walking route at {(eastWest?"x":"z")}={metres}.");
            reached++;
        }
        foreach (int z in new[]{-218,-184,-142,-115,-86,-57,-37,17,32,48,87,112,142,165,194,217}) Cross(false,z);
        foreach (int x in new[]{-165,-142,-109,-91,-48,41,72,97,110,142,165}) Cross(true,x);
        return reached;
    }
}
