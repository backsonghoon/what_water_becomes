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
                o.pos = TransformObjectToWorld(position);
                o.clip = TransformWorldToHClip(o.pos);
                o.normal = TransformObjectToWorldNormal(normal);
                o.local = position;
                o.label = uv;
                o.surf = surf;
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

            half4 WaterFragment(WaterPoint i) : SV_Target
            {
                float3 v = normalize(GetCameraPositionWS()-i.pos);
                float3 smoothN = normalize(i.normal);
                // Fine ripples travel with the two crests in material space,
                // so their direction follows the new silhouette as it turns.
                float3 p = i.local;
                float2 surf = i.surf * saturate(_Surge*12.);
                float3 stream = p;
                stream.y = (abs(i.label.y-.5) - .68*_Travel)*5.5;
                stream.xz *= 1.0 - .23*surf.y;
                float3 w = lerp(capillary(p,_Clock),capillary(stream,_Clock),
                                saturate(.52*_Surge+.48*surf.y));
                float3 bump = TransformObjectToWorldDir(w,false);
                float3 n = normalize(smoothN + bump*(.036+.019*_Surge+.050*surf.y));
                float nv = saturate(dot(n,v));
                float3 enter = refract(-v,n,1.0/1.333);
                float3 refl = reflect(-v,n);

                // Analytic second interface for the ball, gradually flattened
                // towards its local midplane as each cross section stretches.
                float3 radial = normalize(TransformObjectToWorldDir(p));
                float3 axis = TransformObjectToWorldDir(float3(0,1,0));
                float3 side = normalize(lerp(radial, n-axis*dot(n,axis)*lerp(.86,.25,_Surge), _Phase));
                float lengthInWater = max(.01,-2*dot(side,enter));
                float3 exitNormal = normalize(side + enter*lengthInWater + bump.zxy*(.051+.031*_Surge));
                float3 outgoing = refract(enter,-exitNormal,1.333);
                float tir = 1-step(.01,dot(outgoing,outgoing));
                float3 bounce = reflect(enter,exitNormal);
                outgoing = lerp(outgoing,bounce,tir);
                // Sample the actual sky along the refracted ray. Open patches
                // transmit the cloud detail with very little colour loss.
                float3 through = lerp(lightField(outgoing),skyBackdrop(outgoing),.21+.064*_Phase);
                float3 reflection = lightField(refl);

                float depth = lengthInWater * lerp(1.,.51,_Phase) * (1.+.25*_Surge);
                float3 absorb = exp(-float3(.48,.175,.083)*depth);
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
                c += float3(.82,.985,1.)*breaking;
                float meniscus = bell((nv-.32+.055*current)*38);
                float3 iceBlue = float3(.54,.90,1.);
                c += iceBlue*(caustic*(.16 + .28*edge) + meniscus*.28 + .09*pow(edge,3));
                c += reflection * (.045+.16*edge) * saturate(.6+current);
                float3 spec = float3(.84,.949,1);
                float crest = dot(refl,normalize(float3(.19,.89,-.31)));
                float causticArc = dot(outgoing,normalize(float3(-.27,.64,.6)));
                c += spec*.38*bell((crest-.86)*21)*smoothstep(.1,.55,n.y);
                c += spec*bell((causticArc-.89)*30)*(.3+.54*saturate(current+.3));
                // A thin dark band just inside the grazing highlight separates
                // the water from backlit white clouds.
                float contour = bell((nv-.19)*10);
                c *= 1.-.65*contour;
                c += spec*.36*bell((nv-.09)*23);
                float spine = bell(i.label.x * 39) * smoothstep(.29,.4,i.label.y)*_Spine;
                c += iceBlue*spine*(.57+.26*current);
                float2 waterUV = float2(p.x,i.label.y*lerp(3.22,7.45,_Phase)) + .033*w.xy;
                // Keep bubble spacing in material coordinates. Only the fine
                // normal field changes direction at the middle of the mesh.
                float air = saturate(.24*_Surge+.55*surf.y+.33*surf.x);
                float mask = smoothstep(.12,.53,nv);
                c = bubbles(c, waterUV*9.2 - float2(0,_Clock*1.13),mask*(.19+.61*air));
                c = bubbles(c, waterUV*18.7 - float2(0,_Clock*2.53),mask*(.14+.59*air));
                if (_Filament > .5) c = float3(.32,.85,1.22);
                return half4(c,1);
            }
            ENDHLSL
        }
    }
}
