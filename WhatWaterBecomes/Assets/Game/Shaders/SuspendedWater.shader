Shader "What Water Becomes/Suspended Water"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Liquid"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex WaterVertex
            #pragma fragment WaterFragment
            #pragma target 3.5
            #include "SkyLighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Clock;
                float _Phase;
                float _Surge;
                float _Travel;
                float _Spine;
                float _Filament;
                float _Spray;
                float _Contraction;
                float4 _Character; // world centre, then 0 = ordinary water, 1..3 = body, face, eyes
            CBUFFER_END

            struct WaterPoint
            {
                float4 clip : SV_POSITION;
                float3 pos : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 local : TEXCOORD2;
                float2 label : TEXCOORD3;
                float2 surf : TEXCOORD4;
            };

            WaterPoint WaterVertex(float3 position : POSITION, float3 normal : NORMAL, float2 uv : TEXCOORD0, float2 surf : TEXCOORD1)
            {
                WaterPoint o;
                o.normal = TransformObjectToWorldNormal(normal);
                if (_Character.w > .5)
                {
                    // All skinned pieces sample one field, including the thin
                    // face and eyes. Their UV channels belong to the source atlas.
                    float3 p = TransformObjectToWorld(position) - _Character.xyz;
                    o.local = p;
                    o.label = float2(0,.5+p.y/2.6);
                    o.surf = 0;
                    float3 flow = sin(5.7*p.yzx + 2.9*_Clock + sin(3.6*p.zxy - 2.1*_Clock))
                                + .41*sin(12.5*p.zxy - 4.1*_Clock);
                    p += flow * (.013 + .062*_Surge);
                    // Hands spread along the breaking sheet before the tip rises.
                    p.xz *= 1 + .48*_Contraction;
                    p.y *= 1 - .56*_Contraction;
                    o.pos = _Character.xyz + p*(1-_Contraction);
                }
                else
                {
                    o.local = position*(1-_Contraction);
                    o.pos = TransformObjectToWorld(o.local);
                    o.label = uv;
                    o.surf = surf;
                }
                o.clip = TransformWorldToHClip(o.pos);
                return o;
            }

            // A travelling capillary wave field. A few larger waves move the
            // geometry, these much smaller waves alter the interface normal only.
            float3 capillary(float3 p, float t)
            {
                // Two different flow directions carry fine ripples past each
                // other instead of slowly warping the entire silhouette.
                float3 drift = p*float3(1.,.76,1.) + .092*sin(4.8*p.yzx+t*1.92)
                             + .057*sin(8.6*p.zxy-t*2.5);
                float3 q = mul(float3x3(.36,.48,-.80,-.80,.60,.0,.48,.64,.60),drift);
                float3 a = sin(float3(13.,17.,23.)*q+1.33*cos(11*q.yzx+t*2.95) - t*5.6);
                float3 b = sin(float3(32.,39.,42.)*q.yzx+1.24*sin(15*q.zxy-t*2.5) + t*9.6);
                float3 c = sin(74*q.zxy + 1.75*sin(29*p.yzx+t*3.2) - t*16.);
                return a + .44*b + .17*c;
            }

            // Tiny air inclusions, confined to the shaded interior. The coordinate
            // field travels with the expanding surface.
            float3 bubbles(float3 baseColor, float2 coord, float density)
            {
                float2 tile = floor(coord);
                float seed = hash21(tile);
                float2 d = frac(coord)-.5-.58*(float2(hash21(tile+7),hash21(tile-5))-.5);
                float r = .023+.135*pow(seed,6);
                float span = max(.008,length(fwidth(coord))*.45);
                float dist = length(d);
                float mask = (1-smoothstep(r-span,r+span,dist)) * smoothstep(.63,.97,hash21(tile+13));
                float inner = smoothstep(.48*r-span,.78*r+span,dist);
                float sparkle = bell(length(d+float2(.35,-.39)*r)/(.27*r+span));
                float3 bead = baseColor*.35 + float3(.61,.92,1)*(inner*max(0.,-d.y/r)*1.6 + sparkle*3);
                return lerp(baseColor,bead,mask*density);
            }

            // Approximate the light collected along a refracted chord.
            // The sun, surface normal and both rays are in world space.
            float3 sunScatter(float3 n, float3 v, float3 transmitted,
                              float3 exitN, float3 absorb, float depth, float3 ripple,
                              float tir, float rim)
            {
                float3 L = skySun();
                float face = saturate(dot(n,L));
                float back = saturate(dot(exitN,L));
                // Capillary waves break the reflection of the same sun into
                // facets. The wider sky reflection uses the smoother normal.
                float3 detail = _Character.w > .5 ? ripple.zxy : TransformObjectToWorldDir(ripple.zxy,false);
                float3 facet = normalize(n + .113*detail);
                float flash = saturate(dot(reflect(-v,facet),L));
                float focus = saturate(dot(transmitted,L));

                // A broad shoulder surrounds a sharp, bright sun image on
                // each facet. HDR values feed the scene's existing bloom.
                float glint = (.34*pow(flash,30) + 5.7*pow(flash,128)
                              + 22*pow(flash,640)) * smoothstep(.02,.29,face);
                float caustics = (1.-tir)*(.58*pow(focus,14) + 5.4*pow(focus,135));
                float3 inside = refract(-L,n,1./1.333);
                float fold = dot(inside,exitN);
                float band = bell((fold-.69+.045*ripple.x)*13.)
                           + .55*bell((fold-.42-.031*ripple.z)*21.);
                float gain = (.29+.71*face)*(.52+.48*saturate(.55+ripple.y*.55));
                float path = 1.-exp(-1.32*depth);
                float3 haze = float3(.80,.94,1.) * path *
                    (.009 + .044*face + .032*back + .105*face*face);
                // When the refracted light grazes the far surface, a second
                // narrow caustic forms under moving folds and at the rim.
                float grazing = dot(facet,L);
                float arc = bell(12.*(fold-.59+.14*ripple.y)) +
                            bell(16.*(fold-.82+.077*ripple.x));
                float strands = bell((grazing-.51+.17*ripple.z)*13.) +
                                rim*bell((grazing-.22+.12*ripple.y)*10.);
                float sparkle = arc*strands*(.64+4.6*rim+3.7*face);
                caustics += sparkle + .68*arc*face;
                float3 light = haze + absorb*(caustics + band*gain*(.41+rim));
                return _MainLightColor.rgb * (glint + light);
            }

            // Individual beads have their own curved exit surface. Use the
            // local normal rather than the direction from the central body.
            float3 sprayLight(float3 n, float3 v)
            {
                float nv = saturate(dot(n,v));
                float3 r = reflect(-v,n);
                float3 enter = refract(-v,n,1./1.333);
                float3 exitN = reflect(n,enter);
                float3 transmitted = refract(enter,-exitN,1.333);
                float3 light = skyBackdrop(transmitted)*float3(.49,.78,.98);
                light = lerp(light, lightField(r),.21+.76*pow(1-nv,4));
                float3 sun = skySun();
                float flash = saturate(dot(r,sun));
                float focus = saturate(dot(transmitted,sun));
                // A blue band inside the sunlit edge keeps small drops
                // legible against clouds as well as clear sky.
                light *= 1.-float3(.94,.84,.67)*bell((nv-.39)*5.);
                float rim = bell((nv-.62)*12.)+.64*bell((nv-.11)*16.);
                light += _MainLightColor.rgb*(.009+.18*rim+.12*pow(saturate(dot(n,sun)),4));
                light += _MainLightColor.rgb*(10.*pow(flash,82)+.62*pow(flash,15)
                                            +2.2*pow(focus,22)+.31*bell((nv-.12)*15.));
                return light;
            }

            half4 WaterFragment(WaterPoint i) : SV_Target
            {
                float3 v = normalize(GetCameraPositionWS()-i.pos);
                float3 smoothN = normalize(i.normal);
                if (_Spray>.5)
                {
                    // Detached sheets keep their own rippling surface.
                    // Use world coordinates so a new morph cannot turn the light.
                    if (i.label.x>.5)
                    {
                        float3 w = capillary(i.pos,_Clock);
                        float3 n = normalize(smoothN+.17*w);
                        float3 c = sprayLight(n,v);
                        float rim = 1.-saturate(dot(smoothN,v));
                        float lace = smoothstep(.14,1.1,w.y-.36*w.x+.41*w.z);
                        c += float3(.76,.94,1.)*(.01+.54*rim*rim*lace);
                        return half4(c,1);
                    }
                    return half4(sprayLight(smoothN,v),1);
                }
                // Fine ripples travel with the two crests in material space,
                // so their direction follows the new silhouette as it turns.
                float3 p = i.local;
                float2 surf = i.surf * saturate(_Surge*12.);
                float3 stream = p;
                stream.y = (abs(i.label.y-.5) - .49*_Travel)*5.5;
                stream.xz *= 1.0 - .23*surf.y;
                float3 w = lerp(capillary(p,_Clock),capillary(stream,_Clock),
                                saturate(.52*_Surge+.48*surf.y));
                // Keep a travelling ripple on the comparatively still faces.
                float skin = _Phase*(1.-_Surge);
                float3 bump = TransformObjectToWorldDir(w,false)*(1.+.36*skin);
                if (_Character.w > .5) bump = w * (_Character.w > 1.5 ? .53 : 1.12);
                // The colliding ridges carry entrained air for a moment.
                // Anchor the broken highlights to the mesh's moving current.
                float churn = smoothstep(.50,1.16,surf.y);
                float3 n = normalize(smoothN + bump*(.073+.010*_Surge+.050*surf.y+.044*churn));
                float nv = saturate(dot(n,v));
                float3 enter = refract(-v,n,1.0/1.333);
                float3 refl = reflect(-v,n);

                // Analytic second interface for the ball, gradually flattened
                // towards its local midplane as each cross section stretches.
                float3 radial = normalize(TransformObjectToWorldDir(p));
                float3 axis = TransformObjectToWorldDir(float3(0,1,0));
                float3 side = normalize(lerp(radial, n-axis*dot(n,axis)*lerp(.86,.25,_Surge), _Phase));
                if (_Character.w > .5) side = normalize(lerp(smoothN,n,.68));
                float lengthInWater = max(.01,-2*dot(side,enter));
                float3 exitNormal = normalize(side + enter*lengthInWater + bump.zxy*(.051+.031*_Surge));
                float3 outgoing = refract(enter,-exitNormal,1.333);
                float tir = 1-step(.01,dot(outgoing,outgoing));
                float3 bounce = reflect(enter,exitNormal);
                outgoing = lerp(outgoing,bounce,tir);
                // Sample the actual sky along the refracted ray. Open patches
                // transmit the cloud detail with very little colour loss.
                float3 through = lerp(lightField(outgoing),skyBackdrop(outgoing),.34+.054*_Phase);
                float3 reflection = lightField(refl);

                float depth = lengthInWater * lerp(1.,.51,_Phase) * (1.+.25*_Surge);
                float3 absorb = exp(-float3(.315,.156,.093)*depth);
                if (_Character.w > .5)
                    absorb *= exp(-float3(.94,.26,.056)*depth);
                float3 c = through*absorb*lerp(1.,.85,_Surge) + float3(.001,.009,.016)*depth;
                // Close to the edges, two nearby water-air interfaces
                // produce narrow white arcs against a darker interior.
                float lip = saturate(1.-abs(nv-.46)*2.4);
                c *= 1.-.20*lip*_Surge;
                float seam = .5+.5*sin(9*p.y+5*p.x+1.1*w.x-_Clock*2.1);
                float3 scatter = float3(.001,.015,.02)*(.28+seam*.74);
                c += _Phase*(scatter + through*float3(.0,.012,.02));
                float edge = 1-saturate(dot(smoothN,v));
                float fresnel = .021+.979*pow(1-nv,5);
                c += lightField(bounce)*float3(.04,.07,.085)*(edge+.09);
                c = lerp(c,reflection,saturate(fresnel + edge*.095));

                // Grazing paths focus on curved folds near the meniscus.
                float caustic = bell((dot(enter,exitNormal)-.695)*31);
                float current = dot(w,float3(.22,.45,.33));
                float streak = sin(27*p.x + 8*p.y + 4.5*w.x + _Clock*7.8);
                float fold = bell((nv-.52+.125*current)*46.);
                float breaking = (.21*_Surge+.68*surf.x+.31*surf.y)*(.57+.30*streak)*(.014+fold+caustic);
                breaking += surf.x*(.065+.14*edge+.22*bell((nv-.33+.048*current)*13.));
                float ripple = sin(91*p.z+68*p.y+3.4*w.x+2.7*w.z-_Clock*14.3);
                float lace = smoothstep(.21,1.08,w.x*.65+w.y*.39-w.z*.31+.54*ripple);
                breaking += churn*(.043+.29*lace+.11*edge);
                breaking += .18*saturate(surf.x)*lace*(1.0+edge);
                c += float3(.82,.985,1.)*breaking;
                float meniscus = bell((nv-.32+.055*current)*38);
                float3 iceBlue = float3(.54,.90,1.);
                c += iceBlue*(caustic*(.16 + .28*edge) + meniscus*.28 + .09*pow(edge,3));
                c += reflection * (.045+.16*edge) * saturate(.6+current);
                float3 spec = float3(.84,.949,1);
                c += sunScatter(n,v,outgoing,exitNormal,absorb,depth,w,tir,edge);
                // A thin dark band just inside the grazing highlight separates
                // the water from backlit white clouds.
                float contour = bell((nv-.19)*10);
                c *= 1.-.65*contour;
                c += spec*.36*bell((nv-.09)*23);
                float spine = bell(i.label.x * 39) * smoothstep(.29,.4,i.label.y)*_Spine;
                c += iceBlue*spine*(.57+.26*current);
                float2 waterUV = float2(p.x,i.label.y*lerp(3.22,7.45,_Phase)) + .033*w.xy;
                if (_Character.w > .5) waterUV = p.xy + .009*w.xy;
                // Keep bubble spacing in material coordinates. Only the fine
                // normal field changes direction at the middle of the mesh.
                float air = saturate(.24*_Surge+.55*surf.y+.33*surf.x);
                float mask = smoothstep(.12,.53,nv);
                c = bubbles(c, waterUV*9.2 - float2(0,_Clock*1.13),mask*(.19+.61*air));
                c = bubbles(c, waterUV*18.7 - float2(0,_Clock*2.53),mask*(.14+.59*air));
                // Different optical depths keep the expression legible while
                // still carrying the sky, moving caustics and bubbles.
                if (_Character.w > 2.5)
                {
                    c = c*float3(.018,.045,.088) + float3(.001,.009,.026);
                    c += float3(.15,.57,.91)*(.48*pow(edge,4) + .22*caustic);
                    c += 1.06*pow(saturate(dot(refl,normalize(float3(-.43,.59,-.68)))),380);
                }
                else if (_Character.w > 1.5)
                    c = c*float3(.72,.92,.99) + float3(.22,.53,.62)*(.94-.57*edge);
                if (_Filament > .5) c = float3(.32,.85,1.22);
                return half4(c,1);
            }
            ENDHLSL
        }
    }
}
