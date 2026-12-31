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
        var water=player.GetComponentInChildren<WaterMorph>();
        Check(water,"Missing player surface.");
        using var binding=new UnityEditor.SerializedObject(water);
        var view=binding.FindProperty("view").objectReferenceValue as Camera;
        // The orbit and zoom can change while the verification runs.
        Check(view && view==Camera.main && !view.orthographic && Approximately(view.fieldOfView,53),
              "Missing rainforest camera or incorrect field of view.");
        var material=water.GetComponent<MeshRenderer>().sharedMaterial;
        Check(material && material.shader.isSupported && material.FindPass("PlayerMask")>=0 &&
              material.FindPass("PlayerOutline")>=0,"Missing player outline passes.");
        CheckScenery(land);
        int routes=CheckGround(land,player.GetComponent<CharacterController>());
        return $"{land.childCount} terrain tiles, {routes} transects reachable from spawn through the rainforest.";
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
        var floor=land.GetComponentInChildren<MeshRenderer>().sharedMaterial;
        Check(floor && floor.GetTexture("_BaseMap") && floor.GetTexture("_BaseMap").name=="LeafLitter" && floor.GetTexture("_Moss"),
              "Missing forest floor.");
        var relief=floor.GetTexture("_Relief") as Texture2D;
        Check(relief && relief.name=="WaterDetail" && relief.mipmapCount>1 && !relief.isDataSRGB,
              "Missing linear, mipmapped relief on the floor.");
        Check(floor.shader.isSupported && !root.Find("Shallows") && !root.Find("Hillside water") &&
              root.GetComponentsInChildren<AudioSource>(true).Length==1,"Unexpected water layer or audio on the court.");
        var forest=root.GetComponentInChildren<Rainforest>();
        Check(forest && forest.isActiveAndEnabled && forest.layout && forest.foliage && forest.atmosphere,
              "Missing rainforest or weather.");
        var layout=forest.layout;
        Check(layout.habitat && !layout.habitat.isDataSRGB && floor.GetTexture("_Habitat")==layout.habitat &&
              forest.foliage.GetTexture("_Habitat")==layout.habitat &&
              forest.atmosphere.GetTexture("_Habitat")==layout.habitat,"Canopy or height lookup is disconnected.");
        Check(layout.mist && layout.rainfall && layout.wildlife && forest.rain && forest.rain.loop &&
              forest.rain.clip && forest.rain.clip.name=="CanopyRain","Missing canopy effects or ambience.");
        Check(forest.foliage.shader.isSupported && forest.atmosphere.shader.isSupported &&
              forest.foliage.enableInstancing,"Unsupported rainforest materials.");
        var solid=forest.GetComponent<MeshCollider>();
        Check(solid && solid.enabled && solid.sharedMesh && !solid.isTrigger,"Missing tree collisions.");
        int trunks=0;
        foreach (var stand in layout.stands)
        {
            Check(stand.plant && stand.sites.Length>0 && stand.range>0,"Empty or invalid planting group.");
            if (!stand.plant.name.StartsWith("Kapok ")) continue;
            foreach (var site in stand.sites)
            {
                // The collider is a single mesh with one open ring per tree.
                // Check its location as well as the total number of vertices.
                Vector3 p=forest.transform.TransformPoint((Vector3)site)+Vector3.up*2;
                var ray=new Ray(p+Vector3.right*2.1f,Vector3.left);
                if (!solid.Raycast(ray,out _,2.1f))
                    throw new InvalidOperationException("Missing solid trunk at "+p);
                trunks++;
            }
        }
        Check(trunks>0 && solid.sharedMesh.vertexCount==trunks*20,"Mismatched tree cores.");
        var terrain=land.GetComponentsInChildren<MeshCollider>();
        Check(terrain.Length==192 && !root.GetComponentInChildren<BoxCollider>(true) &&
              root.GetComponentsInChildren<MeshCollider>(true).Length==terrain.Length+1 &&
              root.GetComponentsInChildren<MeshRenderer>(true).Length==terrain.Length,
              "Unexpected surface, collider or missing terrain.");
        var bounds=new Bounds();
        foreach (var col in terrain)
        {
            Check(col && col.sharedMesh && col.transform.parent==land &&
                  col.GetComponent<MeshFilter>().sharedMesh==col.sharedMesh &&
                  col.GetComponent<MeshRenderer>().sharedMaterial==floor,"Hidden or mismatched collision geometry.");
            bounds.Encapsulate(col.sharedMesh.bounds);
        }
        var extent=new Vector2(bounds.size.x,bounds.size.z);
        Check(extent==new Vector2(576,636) && layout.groundSize==extent,
              "The canopy and terrain must span the expanded court.");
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
        var previous=new Vector2((265.6f-inset)*4/3,(297.6f-inset)*1.5f);
        Check(Abs(size.x/previous.x-1.5f)<.00001f && Abs(size.y/previous.y-4f/3)<.00001f,
              "Player travel area must double after capsule clearance.");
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
        // The previous limits were around 175 m east/west and 221 m north/south.
        foreach (int z in new[]{-292,-268,-245,245,268,292}) Cross(false,z);
        foreach (int x in new[]{-260,-232,-200,200,232,260}) Cross(true,x);
        return reached;
    }
}
