Shader "What Water Becomes/Suspended Water"
{
    Properties
    {
        _Clarity("Water clarity", Range(0,1)) = .98
        _AirPockets("Trapped air", Range(0,1)) = .92
        [NoScaleOffset] _WaterDetail("Water detail (RG slope, B focus, A foam)",2D) = "gray" {}
        _FoamStrength("Breaking foam", Range(0,2)) = .78
        _FocusStrength("Caustic light", Range(0,2)) = 1
        [HideInInspector] _FaceWrite("Face stencil write mask", Float) = 0
        [HideInInspector] _FaceRead("Face stencil read mask", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        HLSLINCLUDE
            #include "SkyLighting.hlsl"

            TEXTURE2D(_WaterDetail);
            SAMPLER(sampler_WaterDetail);

            CBUFFER_START(UnityPerMaterial)
                float _FoamStrength;
                float _FocusStrength;
                float _Breakage;
                float _Clarity;
                float _AirPockets;
                float _Clock;
                float _Phase;
                float _Surge;
                float _Travel;
                float _Spine;
                float _Filament;
                float _Spray;
                float _Contraction;
                float _Cascade;
                float _PlayerJump;
                float _JumpTuck;
                float _JumpArms;
                float _DropTaper;
                float _DashForm;
                float _FootHeight;
                float4 _Character; // world centre, then 0 = ordinary water, 1..3 = body, face, eyes
                float4 _Current;   // filtered motion in XZ, speed, lift-off
                float4 _Slosh;     // horizontal displacement, agitation, rebound
                float4 _EyeCenter; // head-space eye midpoint in world axes, inverse scale
                float3 _EyeRight;
                float3 _EyeUp;
                float4 _FaceAnchor; // front of the free surface, rig-to-drop handoff
                float3 _FaceUp;
                float3 _FaceScale;
                float4 _Shape;     // vertical strain, axial strain, free pivot, planted offset
                float4 _Balance;   // turn, stride, weight transfer, blink
                float4 _LiquidMotion; // travelling phase, compression, vertical speed, lateral rebound
                float4 _Wall;      // normal in XZ, pressure, recoil
                float4 _Facing;    // forward direction, dash lean
                float4 _Spin;      // cosine, sine, spread, turning
                float4 _Mouth;     // world-space throat and jaw opening
                float3 _JetAim;   // pitched launch axis shared with the fluid
                float _JawStrain;  // signed squeeze and rebound at launch
                float3 _JetLoad;   // bracing weight, travelling phase, pressure pulse
                float _JetTravel; // horizontal distance travelled at launch speed
            CBUFFER_END

            struct WaterPoint
            {
                float4 clip : SV_POSITION;
                float3 pos : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 local : TEXCOORD2;
                float2 label : TEXCOORD3;
                float3 surf : TEXCOORD4;
                float cavity : TEXCOORD5;
            };

            float3 spinYaw(float3 v)
            {
                if (_Spin.w>0) v.xz = _Spin.x*v.xz+_Spin.y*float2(v.z,-v.x);
                return v;
            }

            // Carry the cheek with the eye midpoint, then let the looser
            // parts travel farther as the body squashes and stretches.
            float3 waterBody(float3 p)
            {
                float t = _Clock;
                float3 eyeOffset = p-_EyeCenter.xyz;
                float eyeHeight = dot(eyeOffset,_EyeUp);
                float eyeSide = dot(eyeOffset,_EyeRight);
                float eyeDepth = dot(eyeOffset,cross(_EyeRight,_EyeUp));
                float face = (1-smoothstep(.235,.40,abs(eyeSide)*_EyeCenter.w))
                           * (1-smoothstep(.094,.24,abs(eyeHeight)*_EyeCenter.w))
                           * smoothstep(-.24,-.06,eyeDepth*_EyeCenter.w);
                if (_EyeCenter.w==0)
                    face = smoothstep(.25,.63,dot(_Facing.xz,p.xz))*(1-smoothstep(.25,.54,abs(p.y+.13)));
                float3 held = _EyeCenter.w>0 ? eyeOffset*(face*(1-_FaceAnchor.w)) : 0;
                p -= held;
                float h = saturate((p.y+1.29)/2.35);
                float moving = _Current.z;
                float tide = _LiquidMotion.x;
                float loadWave = _LiquidMotion.y;
                float vertical = _LiquidMotion.z;
                float rush = .57*moving+.43*_Slosh.z;
                float a = 3.8*p.y + 2.64*t + .52*sin(2.6*p.x-1.91*t)+.42*tide;
                float b = 5.1*p.y - 3.39*t + .69*cos(2.3*p.z+2.35*t)-.71*tide;
                float2 roll = float2(sin(a)+.41*cos(b),cos(.83*a)-.61*sin(b));
                float stretch = 1+.036*sin(3.43*t)+.021*sin(5.8*t+.8)
                              - .105*moving-.074*_Slosh.z+.045*_Slosh.w;
                stretch += .037*_Balance.z+.055*_Wall.z+.13*_Wall.w;
                // Pressure keeps the brow supported when the feet reverse
                // on impact. Jump and dash compression still take over.
                stretch += _Mouth.w*(.92*max(0.,1.-stretch)+.068*moving+.045*_Slosh.z);
                stretch += .084*_JetLoad.x*_JetLoad.z;
                stretch = lerp(stretch,1.,saturate(1.61*abs(_Shape.x)+_JumpTuck));
                stretch += .117*_JawStrain;
                float3 q = p;
                float2 right = float2(_Facing.z,-_Facing.x);
                // Trade height for girth, with the floor as pivot until
                // release. The curl has more freedom than the planted feet.
                q.y += (stretch-1)*(p.y+1.29*(1-_Shape.z));
                q.xz *= rsqrt(stretch);
                // A single rolling bulge travels across the back. Keep the
                // leading cheek and eyes on the denser front.
                float rear = smoothstep(-.12,.83,-dot(p.xz,_Current.xy));
                float swell = .32+.064*roll.x+.046*roll.y;
                float draw = (swell*rear+.21*h*h+.064*dot(p.xz,p.xz))*(1-.84*face);
                q.xz += _Current.xy*(.08*dot(p.xz,_Current.xy)-.14*h*h
                                  - draw*smoothstep(.015,.29,h)*(1-_Current.w));
                q.y += .085*moving*rear*roll.x*smoothstep(.04,.36,h);
                q.xz += _Slosh.xy*(.105+1.12*h*h);
                // Let the gaze lead, carry weight across the planted foot,
                // then let the soft tip of the crest trail through the turn.
                float bank = _Balance.x*(.26*h+.13*face-.54*h*h*h*h);
                q.xz += right*(bank+.102*_Balance.y*h+.18*_LiquidMotion.w*h*h);
                // A running hand follows the shoulder on the upstroke,
                // stretching away into a thin curved cuff as the arm drops.
                float side = dot(p.xz,right);
                float cuff = smoothstep(.74,1.32,abs(side))*(1-face)*(1-_Facing.w);
                q.xz -= _Current.xy*cuff*(.18+.16*side*_Balance.y);
                q.y += cuff*(.19*side*_Balance.y-.08*_Balance.z);
                q.y -= .115*_Balance.x*dot(right,p.xz)*h;
                // A pressure pulse crosses the body. Keep a smooth, readable
                // window at the eyes, and give the loose sides more travel.
                float loose = 1-.89*face;
                float pulse = sin(6.1*p.y-5.1*t+1.6*side+.62*tide);
                float second = sin(4.5*p.y+3.8*t-2.2*side-.48*tide);
                float flex = (.049+.051*rush)*loose;
                if (_JetLoad.x>0)
                {
                    // A fast compression descends from the jaw and meets
                    // the returning swell. Keep the soles and brow quiet.
                    float load = _JetLoad.x*loose*smoothstep(.04,.31,h);
                    float along = dot(p.xz,_Facing.xz);
                    pulse = lerp(pulse,sin(5.8*p.y+_JetLoad.y+1.9*along+.97*side),load);
                    second = lerp(second,sin(4.2*p.y-10.1*t-1.82*side),load);
                    flex += (.077-.044*rush)*load;
                    q.xz += right*(.145*second-.035*pulse)*load;
                    q.xz -= _Facing.xz*(.13*pulse+.11*_JetLoad.z)*load*h;
                    q.y += .054*second*load;
                }
                float wave = flex*(pulse+.55*second);
                q.xz += p.xz*wave+.12*right*(pulse-second)*h*h*loose;
                q.y += (.86*flex*second+.145*loadWave)*cuff;
                q.xz += right*side*cuff*(.047*pulse+.12*loadWave);
                // Flatten the leading edge at the planted foot. On release
                // its heel stretches into a thread while the toes roll up.
                float foot = (1-smoothstep(-1.14,-.72,p.y))*(1-_Current.w);
                float footPhase = _Balance.y*clamp(1.8*side,-1.,1.);
                float press = max(0,footPhase+.4*_Balance.z+loadWave);
                float pull = max(0,-footPhase);
                q.xz += foot*(p.xz*(.18*press+.09*loadWave)-
                              _Current.xy*(.24*pull+.135*press+.078*pulse));
                q.y += foot*(.068*pull-.094*press)*smoothstep(-1.34,-1.13,p.y);
                // Tip the crown into the dash while the lower back streams out.
                q.xz += _Facing.xz*_Facing.w*(.36*h-.24*rear*(1-h));
                q.xz += roll*(.031+.077*h*h+.04*rush)*(1-.76*face);
                q.y += dot(p.xz,roll)*(.024+.016*rush)*smoothstep(0,.17,h)*(1-.74*face);
                float3 flow = sin(5.7*p.yzx+2.9*t+sin(3.6*p.zxy-2.1*t))+
                               .41*sin(12.5*p.zxy-4.1*t);
                q += flow*(.019+.015*rush+.062*_Surge)*(1-.78*face)*smoothstep(0,.12,h);
                if (_JetLoad.x>0)
                {
                    // Past the shoulders, let the rig carry the motion.
                    // A torso-sized wave would fold the small hands flat.
                    float back = -dot(p.xz,_Facing.xz);
                    float arm = smoothstep(.84,1.38,abs(side)+.42*back);
                    float curl = smoothstep(.38,1.33,p.y+.44*back);
                    float3 trail = p;
                    trail.xz += .65*_Slosh.xy-.25*_Current.xy;
                    trail.xz -= _Facing.xz*(.1*arm+.41*curl);
                    trail.y += curl*(.16+.064*second);
                    q = lerp(q,trail,.91*max(arm,curl)*_JetLoad.x);
                }
                if (_DashForm>0)
                {
                    // Draw the limbs back into the sheet while the face dives
                    // into its leading drop. Preserve the existing dash lean.
                    float dive = smoothstep(0,.72,_DashForm);
                    float2 across = float2(_Facing.z,-_Facing.x);
                    float width = dot(q.xz,across);
                    q.xz -= across*width*(.38*dive);
                    q.xz += _Facing.xz*dive*(.27-.46*width*width-.22*q.y);
                    q.y = lerp(q.y,.54*q.y-.45-.15*dot(q.xz,_Facing.xz),dive);
                }
                if (_JumpTuck>0)
                {
                    // Draw up the feet and round the crown. The arms use
                    // their own skinned pose beyond the shoulder.
                    float feet = smoothstep(.46,1.09,-p.y)*smoothstep(0,.42,_JumpTuck);
                    float crown = smoothstep(.49,1.16,p.y)*smoothstep(.34,.76,_JumpTuck);
                    float toes = smoothstep(.84,1.16,-p.y)*_Current.w*(1-smoothstep(.12,.37,_JumpTuck));
                    q.y += .22*feet-.17*crown-.19*toes;
                    q.xz -= right*dot(q.xz,right)*(.39*feet-.22*toes);
                    float fold = max(feet,crown);
                    float invRadius = rsqrt(max(dot(q,q),.0001));
                    float limbScale = lerp(1.,min(1.,.81*invRadius),fold);
                    float roundness = .97*smoothstep(.28,.71,_JumpTuck);
                    q *= lerp(limbScale,.985*invRadius,roundness);
                    // A rounded drop has no extended feet. Keep its underside
                    // in the pool as the rig takes over from the moving core.
                    q.y -= .305*roundness*(1-_Shape.z);

                    // Carry the free surface's rising profile through the
                    // transfer. A fuller shoulder draws out a tapering heel.
                    float taper = max(0.,_DropTaper)*_Shape.z*(1-smoothstep(.04,.5,_DashForm));
                    float y = clamp(q.y,-1.,1.);
                    float tail = max(0.,-y);
                    float fourth = tail*tail*tail*tail;
                    q.xz *= rsqrt(1+taper*(2.75*fourth-1.16*y));
                    q.y -= taper*(.58*(y*y-.2)+.55*tail*fourth);
                }
                if (_Spin.z>0)
                {
                    // Narrow the base and roll the crest slightly behind
                    // the cheeks. Let a shallow helical ripple climb the core.
                    float2 axis = p.xz*rsqrt(.04+dot(p.xz,p.xz));
                    float phase = 7.4*p.y-9*t;
                    float wave = dot(axis,float2(cos(phase),sin(phase)));
                    float twist = (.46-h)*.78*(1-.87*face);
                    float2 swirl = p.xz+twist*float2(p.z,-p.x);
                    swirl *= 1+(.21*(h-.42)+.052*wave)*(1-.76*face);
                    q.xz = lerp(q.xz,swirl,.83*_Spin.z);
                    q.y = lerp(q.y,p.y+.04*wave*loose,.65*_Spin.z);
                }
                // Stretch after rounding so the liquid mesh and rig overlap
                // with the same aspect ratio. Opposing cross-section scales
                // preserve volume, including at the most compressed pose.
                float verticalScale = 1+_Shape.x;
                float longitudinal = 1+_Shape.y;
                q.y += _Shape.x*(q.y+1.29*(1-_Shape.z))+_Shape.w;
                q.xz *= rsqrt(verticalScale);
                float depth = dot(q.xz,_Facing.xz);
                float breadth = dot(q.xz,right);
                q.xz += _Facing.xz*depth*_Shape.y-right*breadth*(_Shape.y/longitudinal);

                // Flatten against the contact plane, bulge along the wall
                // and spring back. The capsule itself stays at the contact.
                float2 tangent = float2(_Wall.y,-_Wall.x);
                q.xz += tangent*dot(tangent,q.xz)*(.46*_Wall.z-.29*_Wall.w);
                q.xz += _Wall.xy*((-.38-.54*dot(_Wall.xy,q.xz))*_Wall.z+.74*_Wall.w)*smoothstep(0,.28,h);
                if (_FaceAnchor.w==0)
                {
                    q.xz *= 1+(.48-.57*_Current.w)*_Contraction;
                    q.y *= 1-(.56-.51*_Current.w)*_Contraction;
                }
                // Beyond the shoulder the bones already describe the fluid
                // curve, including its exact outlet position in world space.
                q = lerp(q,p,_Spin.z*smoothstep(1.02,1.52,abs(side)));
                return spinYaw(q+held);
            }

            struct Face
            {
                float3 center, right, up, forward;
            };

            // Follow the animated head until the free surface takes over.
            // Both draw calls use the same frame for the moving brow.
            Face faceFrame()
            {
                Face f;
                float load = _FaceAnchor.w;
                f.center = _Spin.w>0 ? _Character.xyz+spinYaw(_FaceAnchor.xyz-_Character.xyz) : _FaceAnchor.xyz;
                if (load<1)
                    f.center = lerp(_Character.xyz+waterBody(_EyeCenter.xyz),f.center,load);
                f.right = spinYaw(normalize(lerp(_EyeRight,float3(_Facing.z,0,-_Facing.x),load)));
                f.forward = normalize(cross(f.right,spinYaw(lerp(_EyeUp,_FaceUp,load))));
                // Keep the chin off the chest through the lowest stride.
                // The player's heading and the head's roll still lead.
                f.forward = normalize(f.forward+cross(f.forward,f.right)*max(0.,.155-f.forward.y));
                f.up = cross(f.forward,f.right);
                if (_Mouth.w>0)
                {
                    // Seat the inset behind the rim. Tilt it with the crown
                    // without changing the launch angle or the throat.
                    float lockOn = smoothstep(.025,.97,_Mouth.w);
                    float3 axis = spinYaw(_Facing.xyz);
                    float3 up = cross(_JetAim,float3(axis.z,0,-axis.x));
                    float recoil = _JetLoad.x*_JetLoad.z;
                    float3 brow = _Mouth.xyz+(-.172+.028*_JawStrain-.025*recoil)*_JetAim
                                +(1.213+.066*_JawStrain+.034*recoil)*up;
                    f.center = lerp(f.center,brow,lockOn);
                    f.right = normalize(lerp(f.right,float3(axis.z,0,-axis.x),lockOn));
                    f.forward = normalize(cross(f.right,lerp(f.up,up-(.16+.04*recoil)*_JetAim,lockOn)));
                    f.up = cross(f.forward,f.right);
                }
                return f;
            }

            float3 faceVector(Face f, float3 delta, float3 scale)
            {
                float3 normal = cross(_EyeRight,_EyeUp);
                return f.right*(dot(delta,_EyeRight)*scale.x)
                     + f.up*(dot(delta,_EyeUp)*scale.y)
                     + f.forward*(dot(delta,normal)*scale.z);
            }

            void expressionVertex(float3 p, inout WaterPoint o)
            {
                // A high rear camera can see over the compressed water.
                // Hide the inset as it turns out of view, never turn it back.
                float2 viewer = GetWorldSpaceViewDir(_Character.xyz).xz;
                float rear = -dot(viewer,spinYaw(_Facing.xyz).xz)/max(.001,length(viewer));
                if (_Mouth.w>0)
                    rear = lerp(rear,.33-dot(GetWorldSpaceNormalizeViewDir(_Mouth.xyz),_JetAim),_Mouth.w);
                if (rear>=.32)
                {
                    o.pos = _Character.xyz;
                    return;
                }
                Face f = faceFrame();
                float3 delta = faceVector(f,p-_EyeCenter.xyz,_FaceScale);
                o.normal = faceVector(f,o.normal,1.);
                if (_Character.w>2.5) delta -= f.up*(.89*_Balance.w*dot(delta,f.up));
                delta += _JawStrain*(.14*f.up*dot(delta,f.up)-.07*f.right*dot(delta,f.right));
                o.pos = f.center+delta-f.forward*(.095*smoothstep(.04,.32,rear));
                // Only a deliberate change out of the character form
                // contracts the expression into the disappearing skin.
                if (_FaceAnchor.w==0) o.pos = lerp(o.pos,_Character.xyz,_Contraction);
            }

            // Reshape the front of both the rig and the free drop into
            // a bowl. The sides roll into the throat below the raised face.
            void hollowMouth(inout WaterPoint o)
            {
                float3 axis = _JetAim;
                float3 side = normalize(cross(float3(0,1,0),axis));
                float3 up = cross(axis,side);
                float3 offset = o.pos-_Mouth.xyz;
                // A landing can squash the entire rig below the brow. Keep
                // a minimum volume behind the outlet on both body meshes.
                // Project outward from inside the compressed body, leaving
                // the back, limbs and crest free to follow their animation.
                float open = _Mouth.w;
                float load = max(0.,-.59*_Shape.x-.32*_Shape.w+.12*_DashForm);
                float sink = min(.68,.085+1.4*load);
                float3 radii = float3(1.055,1.21+.065*_JawStrain,1.065);
                radii += float3(-.095,.063,-.05)*(_JetLoad.x*_JetLoad.z);
                // The head pitches up but a jump still compresses the
                // body straight down. Keep the ray origin inside the
                // planted shoulders even on the lowest frame of takeoff.
                float2 drop = sink*float2(up.y,axis.y);
                float3 p = (float3(dot(offset,side),dot(offset,up),dot(offset,axis))
                           +float3(0,drop.x,.77+drop.y))/radii;
                float dist = max(.001,length(p));
                float3 ray = p/dist;
                float2 rise = (drop+float2(.18+.055*_JawStrain,0))/radii.yz;
                float b = dot(ray.yz,rise);
                float support = b+sqrt(1.-dot(rise,rise)+b*b)-dist;
                // At the crossover the rig and the free surface are
                // both partially contracted. Support the cheek until
                // the other surface has taken the whole mouth.
                float pressure = open*smoothstep(-1.65,-.79,dot(offset,axis)+drop.y)
                               *(1-smoothstep(.46,.72,_Contraction));
                float push = pressure*.5*(support+sqrt(support*support+.009));
                float3 expand = ray*radii*push;
                offset += side*expand.x+up*expand.y+axis*expand.z;
                o.pos = _Mouth.xyz+offset;
                float3 radial = (offset+.77*axis)/(radii.x*radii.x);
                radial += up*((dot(offset,up)-.18-.055*_JawStrain)/(radii.y*radii.y)
                           -dot(radial,up));
                o.normal = normalize(lerp(o.normal,radial,pressure*smoothstep(-.12,.12,support)));

                float z = dot(offset,axis);
                float2 q = float2(dot(offset,side),dot(offset,up));
                float nearSide = smoothstep(-.89,-.34,z);
                float2 span = float2(.29+.68*open,.09+.84*open+.076*_JawStrain);
                float2 r = q/span;
                float d = length(r);
                float weight = nearSide*open*(1-smoothstep(.87,1.26,d));
                float roll = smoothstep(.25,1.06,d);
                float depth = -.74+.65*roll;
                o.pos += axis*((depth-z)*weight);
                float slope = 4.81*roll*(1.-roll)/max(.01,d);
                float3 inward = normalize(axis-slope*(side*r.x+up*r.y));
                o.normal = normalize(lerp(o.normal,inward,weight));
                o.cavity = weight*(1-smoothstep(.54,1.09,d));
            }

            // Bed the original convex inset in both surfaces. Ease back
            // into the moving water just outside the cheek, leaving the
            // far side of the drop and the detached spray untouched.
            void seatFace(Face f, inout WaterPoint o)
            {
                if (_Mouth.w>0) hollowMouth(o);
                float3 offset = o.pos-f.center;
                float x = dot(offset,f.right);
                float y = dot(offset,f.up);
                float depth = dot(offset,f.forward);
                // Leave clearance at the lower corners through the jaw's
                // rebound and the handoff between both meshes on takeoff.
                float r = (x*x*2.42+y*y*(9.5-2.4*_Mouth.w))*(1.-.24*_Mouth.w);
                float cap = .002-.48*x*x-.33*y*y+.007*_Mouth.w;
                float handoff = _Mouth.w*(1.-_JetLoad.x);
                float weight = (1-smoothstep(1.,2.1,r))*smoothstep(-.53-.55*handoff,-.17-.38*handoff,depth-cap);
                o.pos += f.forward*((cap-depth)*weight);
                float3 normal = normalize(f.forward+.96*x*f.right+.66*y*f.up);
                o.normal = normalize(lerp(o.normal,normal,weight));
            }

            // Project the moving ellipsoid onto the camera plane. Its long
            // axis foreshortens towards the viewer. The shear also tilts the
            // depth plane and the inverse transpose used for lighting.
            WaterPoint fineVertex(float3 center, float3 axis, float2 radii, float air)
            {
                WaterPoint o = (WaterPoint)0;
                float3 v = GetWorldSpaceNormalizeViewDir(center);
                float3 side = cross(v,axis);
                float sinA = length(side);
                float cosA = clamp(dot(axis,v),-1.,1.);
                if (sinA<.0001)
                    side = normalize(cross(v,abs(v.y)<.9 ? float3(0,1,0) : float3(1,0,0)));
                else side /= sinA;
                float3 along = cross(side,v);
                float a = abs(radii.x), b = abs(radii.y);
                float span = length(float2(a*cosA,b*sinA));
                float shear = (b*b-a*a)*sinA*cosA/span;
                float3 offset = side*radii.x+sign(radii.y)*(along*span+v*shear);
                o.clip = TransformWorldToHClip(center+offset);
                // The quad interpolates the two in-plane components. Complete
                // the front hemisphere per pixel instead of tessellating it.
                o.label = sign(radii);
                o.normal = side;
                o.local = along*(a/span);
                o.pos = (v*span-along*shear)/b;
                o.surf = float3(a,rcp(max(1.,o.clip.w)),air);
                return o;
            }

            WaterPoint WaterVertex(float3 position : POSITION, float3 normal : NORMAL, float2 uv : TEXCOORD0, float2 surf : TEXCOORD1)
            {
                WaterPoint o = (WaterPoint)0;
                if (_Spray>2.5 && _Spray<3.5) return fineVertex(position,normal,uv,surf.x);
                o.normal = TransformObjectToWorldNormal(normal);
                if (_Character.w > .5)
                {
                    // All skinned pieces sample one field, including the thin
                    // face and eyes. Their UV channels belong to the source atlas.
                    float3 p = TransformObjectToWorld(position) - _Character.xyz;
                    o.local = p;
                    o.label = float2(0,.5+p.y/2.6);
                    o.surf = 0;
                    if (_Character.w>1.5 && _EyeCenter.w>0)
                    {
                        expressionVertex(p,o);
                        o.clip = TransformWorldToHClip(o.pos);
                        return o;
                    }
                    // Only the core contracts into the free drop. Keep
                    // both wrists in the same world pose as their spray.
                    float side = abs(dot(p.xz,float2(_Facing.z,-_Facing.x)));
                    float arm = _JumpArms*smoothstep(.84,1.14,side);
                    if (_Contraction>=1 && arm==0)
                    {
                        o.pos = _Character.xyz;
                        o.clip = TransformWorldToHClip(o.pos);
                        return o;
                    }
                    // Transport both surface tangents through the same field
                    // so that specular highlights follow the changing outline.
                    float3 skinNormal = o.normal;
                    float3 v = abs(o.normal.y)<.9 ? float3(0,1,0) : float3(1,0,0);
                    float3 s = normalize(cross(v,o.normal))*.005;
                    float3 b = cross(o.normal,s);
                    float3 q = waterBody(p);
                    o.normal = normalize(cross(waterBody(p+s)-q,waterBody(p+b)-q));
                    if (_JumpTuck>0)
                    {
                        // Match the incoming sphere's ripple coordinates and
                        // radial normal before its surface overtakes the rig.
                        float join = smoothstep(.36,.68,_JumpTuck);
                        float3 radial = q;
                        float height = 1+_Shape.x;
                        float sole = .305*.97*smoothstep(.28,.71,_JumpTuck);
                        // Undo the planted pivot before evaluating the ellipsoid
                        // normal. Otherwise a deep squash reflects the underside.
                        radial.y -= _Shape.w+(1-_Shape.z)*(1.29*_Shape.x-height*sole);
                        float3 drop = float3(dot(radial.xz,float2(_Facing.z,-_Facing.x)),
                                             radial.y,dot(radial.xz,_Facing.xz));
                        o.local = lerp(p,drop,join);
                        radial.y /= height*height*height;
                        o.normal = normalize(lerp(o.normal,normalize(radial),join));
                    }
                    o.pos = _Character.xyz + q*(1-_Contraction);
                    // Shrink into the low dash stream, not the standing pivot.
                    o.pos.y -= .48*_DashForm*_Contraction;
                    // Keep the feet in the pool as the body rises out of it.
                    o.pos.y -= _FootHeight*(1-(1-_Contraction)*(1-.56*_Contraction));
                    if (arm>0)
                    {
                        o.pos = lerp(o.pos,_Character.xyz+spinYaw(p),arm);
                        o.normal = normalize(lerp(o.normal,spinYaw(skinNormal),arm));
                        o.local = lerp(o.local,p,arm);
                    }
                }
                else
                {
                    o.local = position*(1-_Contraction);
                    o.pos = TransformObjectToWorld(o.local);
                    o.pos.y -= _FootHeight;
                    o.label = uv;
                    o.surf = float3(surf,0);
                }
                if (_FaceAnchor.w>0 || (_Character.w>.5 && _EyeCenter.w>0 && _Contraction==0))
                    seatFace(faceFrame(),o);
                o.clip = TransformWorldToHClip(o.pos);
                return o;
            }
        ENDHLSL

        Pass
        {
            Name "Liquid"
            Tags { "LightMode"="UniversalForwardOnly" }
            // Resolve transmission from the opaque scene once at the nearest
            // water surface. Keep depth for overlapping limbs, face and eyes.
            ZWrite On
            Blend Off
            // The depth-tested inset marks its own visible pixels. Detached
            // water skips just those pixels, never a rectangle over the player.
            Stencil
            {
                Ref [_FaceWrite]
                ReadMask [_FaceRead]
                WriteMask [_FaceWrite]
                Comp Equal
                Pass Replace
            }
            HLSLPROGRAM
            #pragma vertex WaterVertex
            #pragma fragment WaterFragment
            #pragma target 3.5
            #if defined(WWB_SCENE_COLOR)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #endif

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

            // Project a world-space displacement in the same units as the
            // scene. Fade it at the viewport boundary instead of smearing the
            // last texel when the player zooms in.
            float3 behindWater(float2 uv, float3 displacement)
            {
                #if !defined(WWB_SCENE_COLOR)
                return float3(.087,.296,.39);
                #else
                float2 slope = TransformWorldToViewDir(displacement,false).xy;
                float2 delta = .5*slope*float2(UNITY_MATRIX_P._m00,UNITY_MATRIX_P._m11*_ProjectionParams.x);
                float2 border = min(uv,1-uv);
                delta *= smoothstep(0,.055,min(border.x,border.y));
                float3 background = SampleSceneColor(uv+delta);
                // The opaque copy only contains the sunlit bed. Include
                // blue-green in-scattering before the clear lens transmits
                // it, strongest where the ochre bank would tint the spray.
                float warm = saturate(.64+1.68*(background.r-background.b));
                float3 light = background*float3(.15,.71,1.02)+float3(.002,.094,.203);
                return lerp(background,light,warm);
                #endif
            }

            // Trace the first water-air interface along the refracted ray.
            // Intersect in unit-sphere space, then restore the ellipsoid's
            // normal and measure how much of the chord runs through air.
            struct Pocket
            {
                float entry, path, coverage;
                float3 normal;
            };

            void intersectAir(inout Pocket hit, float3 p, float3 dir, float limit,
                              float3 center, float3 radii, float pixel)
            {
                float3 q = (p-center)/radii;
                float3 d = dir/radii;
                float invA = rcp(dot(d,d));
                float mid = -dot(q,d)*invA;
                float3 closest = q+d*mid;
                float inside = 1-dot(closest,closest);
                float chord = sqrt(saturate(inside)*invA);
                float entry = mid-chord;
                float coverage = smoothstep(-pixel,pixel,inside*radii.x);
                if (coverage>0 && entry>0 && entry<hit.entry)
                {
                    hit.entry = entry;
                    hit.path = min(limit-entry,2*chord);
                    hit.coverage = coverage*smoothstep(0,.08,limit-entry);
                    hit.normal = normalize((closest-d*chord)/radii);
                }
            }

            Pocket trappedAir(float3 p, float3 dir, float limit, float pixel)
            {
                Pocket hit = (Pocket)0;
                hit.entry = limit;
                float t = _Clock;
                float3 drift = float3(.046*sin(1.24*t),.069*sin(1.67*t),.038*cos(1.42*t));
                float stretch = 1+.087*sin(2.67*t);
                intersectAir(hit,p,dir,limit,float3(-.17,-.19,.13)+drift,
                             float3(.31*stretch,.216/stretch,.26),pixel);
                intersectAir(hit,p,dir,limit,float3(.36,.11,-.192)-drift.yzx,
                             float3(.132,.15*stretch,.13),pixel);
                intersectAir(hit,p,dir,limit,float3(-.045,.55,.029)+drift.zxy,
                             float3(.068,.063,.07),pixel);
                intersectAir(hit,p,dir,limit,float3(.12,-.54,-.215)+drift.yxz,
                             float3(.055,.067,.055),pixel);
                return hit;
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
            float3 sprayLight(float3 n, float3 v, float3 behind, float path)
            {
                float nv = saturate(dot(n,v));
                float3 r = reflect(-v,n);
                float3 enter = refract(-v,n,1./1.333);
                float3 exitN = reflect(n,enter);
                float3 transmitted = refract(enter,-exitN,1.333);
                float3 through = waterSky(transmitted)*waterAbsorption(path)+WaterScatter*path;
                float3 light = lerp(through,waterTransmission(behind,path),_Clarity);
                float fresnel = .021+.979*pow(1-nv,5);
                light = lerp(light,lightField(r),saturate(fresnel+.095*(1-nv)));
                float3 sun = skySun();
                float flash = saturate(dot(r,sun));
                float focus = saturate(dot(transmitted,sun));
                // Keep the same dark inner contour under the silver edge as
                // the large drop, even at sub-pixel fragment thicknesses.
                light *= 1.-.60*bell((nv-.19)*10.);
                float rim = .55*bell((nv-.62)*12.)+bell((nv-.11)*16.);
                light += WaterRim*(.008+.19*rim+.046*pow(saturate(dot(n,sun)),4));
                light += _MainLightColor.rgb*WaterGlint*(8.*pow(flash,82)+.38*pow(flash,15)
                                                       +1.72*pow(focus,22)+.24*bell((nv-.12)*15.));
                return light;
            }

            // Both taps carry surface slope (RG), concentrated light (B) and
            // trapped air (A). Rotate the second tile AND its slope, so the
            // glints stay aligned as the two scales travel past one another.
            float4 waterDetail(float2 p, float t)
            {
                const float2x2 turn = float2x2(.8,-.6,.6,.8);
                float4 a = SAMPLE_TEXTURE2D(_WaterDetail,sampler_WaterDetail,p+t*float2(.032,-.041));
                float4 b = SAMPLE_TEXTURE2D(_WaterDetail,sampler_WaterDetail,
                                             mul(turn,1.83*p)+t*float2(-.067,.052)+.37);
                float2 slope = 3.4*(a.rg-.5)+1.86*mul(b.rg-.5,turn);
                return float4(slope,.77*a.b+.38*b.b,.79*a.a+.42*b.a);
            }

            // Entrained air controls how much of the fine branching pattern
            // survives. The same crest breaks into wisps as its energy decays.
            float3 whiteWater(float3 c, float4 detail, float air, float focus)
            {
                float density = saturate(air);
                float coverage = smoothstep(.73-.49*density,1.01-.46*density,detail.a);
                float white = saturate(_FoamStrength*density*(.065+1.06*coverage));
                float3 scattered = WaterGlint*(.56+.49*detail.a+.11*detail.b);
                float light = _FocusStrength*focus*(detail.b-.14);
                c += (c+.09)*WaterRim*light;
                return lerp(c,scattered,white);
            }

            // The exit ray of a spherical lens turns back towards the
            // opposite side of the scene. Use both interfaces for the glint,
            // but limit the screen-space shift to a few projected radii.
            half4 dropLight(float3 n, float3 v, float2 uv, float radius, float projection)
            {
                float nv = saturate(dot(n,v));
                float3 ray = reflect(-v,n);
                float3 enter = refract(-v,n,1./1.333);
                float3 exitN = reflect(n,enter);
                float3 transmitted = refract(enter,-exitN,1.333);
                float3 behind = behindWater(uv,projection*(2.75*radius)*(transmitted+v));
                float3 clear = waterTransmission(behind,2.*radius*nv);
                float lower = saturate(.49-n.y);
                float horizon = smoothstep(-.24,.15,transmitted.y);
                float3 sky = lerp(lightField(transmitted),WaterRim,.41*horizon);
                float3 c = lerp(clear,sky,saturate(1.-_Clarity+.31*horizon));
                float3 sun = skySun();
                float flash = saturate(dot(ray,sun));
                float focus = saturate(dot(transmitted,sun));
                float fresnel = .021+.979*pow(1-nv,5);
                c = lerp(c,lightField(ray),fresnel);
                c *= 1.-.59*bell((nv-.22)*10.);
                float arc = bell((nv-.58+.12*n.y)*13.);
                float band = bell((transmitted.y+.026)*10.);
                float key = saturate(dot(n,normalize(v+float3(-.32,.54,.13))));
                c += WaterRim*(.31*arc+.33*band)*lower;
                c += WaterGlint*(.019+.13*arc+1.42*pow(key,122.)+.68*pow(1-nv,4));
                c += WaterGlint*_MainLightColor.rgb*(3.56*pow(flash,92.)+.12*pow(flash,12.)+1.12*pow(focus,28.));
                // A mist bead covers only a few pixels at the play camera.
                c += WaterGlint*(.20+.11*nv)*(1.-smoothstep(.007,.021,radius));
                return half4(c,1);
            }

            half4 fineFragment(WaterPoint i)
            {
                float h2 = 1.-dot(i.label,i.label);
                clip(h2);
                float3 v = normalize(cross(i.local,i.normal));
                float3 n = normalize(i.normal*i.label.x+i.local*i.label.y+i.pos*sqrt(saturate(h2)));
                // Tiny beads need one reflection highlight. Keep full refraction
                // on the large droplets where it is visible.
                float edge = 1-saturate(dot(n,v));
                float flash = saturate(dot(reflect(-v,n),skySun()));
                half3 tint = lerp(WaterRim*.62,WaterGlint,.24+.7*edge*edge);
                half4 c = half4(tint+WaterGlint*(1.8*pow(flash,32)),1);
                c.rgb = lerp(c.rgb,WaterGlint*(.73+.37*h2),saturate(i.surf.z*_FoamStrength));
                return c;
            }

            // Long ropes of aerated water run just inside the clear skin.
            // Sample across the section on a different axis from the surface,
            // so the fine trails move through the wider refracted highlights.
            float3 outletWater(float3 c, float2 section, float s, float pressure, float2 slope)
            {
                float lane = section.y-.37*section.x;
                float surge = sin(3.7*s+3.2*lane+1.3*sin(1.9*s-5.1*section.x));
                float2 p = float2(.193*s,.63*lane+.031*surge)+slope*float2(.009,.023);
                float4 mist = SAMPLE_TEXTURE2D(_WaterDetail,sampler_WaterDetail,p);
                float air = smoothstep(.24,.82,mist.a+.26*surge+.19*mist.b);
                float streak = bell(3.1*sin(21*lane+2.8*section.x+.85*surge+.57*slope.y));
                float density = .035+.63*air+.32*streak*(.64+.36*surge);
                return lerp(c,WaterGlint*(.64+.48*mist.a+.18*mist.b),saturate(pressure*density*_FoamStrength));
            }

            // The front bends the floor grid through a shallow lens. The
            // thin white lip breaks up before the last of the swell dies out.
            half4 lakeWave(WaterPoint i, float3 n, float3 v, float2 uv, float projection)
            {
                float u = i.label.x;
                float strength = i.surf.x*(1.-smoothstep(.28,.92,abs(u)));
                clip(strength-.015);
                float4 detail = waterDetail(.32*i.pos.xz,_Clock*.58);
                float froth = i.label.y+.32*detail.y+.26*detail.a;
                float d = u+.048*detail.x;
                float crest = bell(d*lerp(10.,6.5,saturate(froth-.25)));
                float swell = bell(3.5*u);
                n.xz += .042*detail.xy*swell;
                n = normalize(n);
                float3 flat = refract(-v,float3(0,1,0),.75);
                float3 bent = refract(-v,n,.75);
                float3 shift = bent/max(.25,-bent.y)-flat/max(.25,-flat.y);
                float3 clear = behindWater(uv,projection*shift*.21*strength);
                float3 ray = reflect(-v,n);
                float gleam = bell(10.*(ray.y-.16))+.64*bell(15.*(ray.y-.53));
                float3 water = lerp(clear,lightField(ray),.14*swell);
                water += WaterRim*(.09*gleam+.14*swell+.035*detail.b);
                float air = crest*smoothstep(.12,1.13,froth);
                water = whiteWater(water,detail,.67*air,.37*swell);
                water += WaterGlint*(.16*air+.19*air*air)*_FoamStrength;
                return half4(lerp(clear,water,strength*(.19+.31*swell+.24*crest)),1);
            }

            // Foamy films on the free jet and the reflected wall fan share
            // the same thin, broken rim. Keep the valleys blue.
            half4 sprayFilm(WaterPoint i, float3 n, float3 v, float2 uv, float projection)
            {
                float energy = i.surf.x;
                float u = i.surf.y-5.;
                float2 p = i.label*float2(.87,.61)+float2(0,-2.38*_Clock);
                float4 detail = waterDetail(p,_Clock*.62);
                float fingers = sin(23*i.label.x+1.7*detail.x+3.2*i.label.y-4.*_Clock);
                float tip = smoothstep(.51,1.,u);
                float root = 1.-smoothstep(.11,.52,u);
                float air = .51*detail.a+.36*detail.b+.19*fingers+.11*detail.x;
                // The rim drains into filaments, then into the free droplets
                // taking over the same direction of travel.
                float coverage = air+.94*energy+.6*root-.87*tip-.28;
                coverage -= 1.3*(1.-smoothstep(.01,.27,energy));
                clip(coverage);
                float rim = 1.-smoothstep(.02,.24,coverage);
                float3 clear = behindWater(uv,-projection*.17*energy*n);
                n = normalize(n+.21*float3(detail.x,detail.y,-detail.x*.62));
                float3 c = sprayLight(n,v,clear,.74);
                float edge = 1.-saturate(dot(n,v));
                float oxygen = saturate(.07+.64*air+.37*edge+.48*tip+.75*root);
                c = lerp(c,float3(.091,.29,.62),.28+.16*fingers);
                c = whiteWater(c,detail,oxygen,.76);
                c = lerp(c,WaterGlint*(.77+.42*detail.a),saturate(.71*oxygen*oxygen+.51*rim));
                return half4(lerp(clear,c,saturate(1.7*energy)*smoothstep(0,.09,coverage)),1);
            }

            half4 WaterFragment(WaterPoint i) : SV_Target
            {
                if (_Spray>2.5 && _Spray<3.5) return fineFragment(i);
                float3 v = GetWorldSpaceNormalizeViewDir(i.pos);
                float3 smoothN = normalize(i.normal);
                float2 uv = GetNormalizedScreenSpaceUV(i.clip.xy);
                // The projection matrix includes the orthographic size. In
                // perspective the same displacement also needs the depth divide.
                float projection = unity_OrthoParams.w>.5 ? 1 : rcp(max(1.,-TransformWorldToView(i.pos).z));
                if (_Spray>.5)
                {
                    if (_Spray>3.5)
                    {
                        if (i.surf.y>4.5) return sprayFilm(i,smoothN,v,uv,projection);
                        if (i.surf.y>3.5) return lakeWave(i,smoothN,v,uv,projection);
                        // Advect narrow glints and white water along the
                        // stream, then down the fan and across its foot.
                        bool curtain = i.surf.y>1.5;
                        float time = _Clock*(curtain ? 1. : 2.);
                        float s = curtain ? i.label.x-4.6*time : .55*(i.label.x-_JetTravel);
                        float transverse = curtain ? i.label.y : i.label.y+.62*i.surf.x;
                        float air = curtain ? saturate(i.surf.y-2) : i.surf.y;
                        float2 p = float2(.117*s,.85*transverse+.063*sin(1.7*s+transverse*4.));
                        float4 detail = waterDetail(p,time*.81);
                        // Roll a two-dimensional foam field over the head.
                        // Longitudinal streaks alone converge at the pole.
                        float2 section = float2(i.label.y,i.surf.x);
                        float cap = curtain ? 0 : 1-smoothstep(.39,.98,dot(section,section));
                        if (cap>0)
                            detail = lerp(detail,waterDetail(.54*section+float2(.12,-.21)*time,time),cap);
                        float slope = .051+.11*air;
                        float3 n = normalize(smoothN+slope*float3(detail.x,detail.y,-detail.x*.62));
                        float rim = 1-saturate(dot(smoothN,v));
                        float3 clear = behindWater(uv,-projection*(curtain ? .13 : .31)*n);
                        float3 c = sprayLight(n,v,clear,curtain ? .93 : 1.67);
                        float filament = (1-cap)*bell(3.7*sin(17*p.y+.63*detail.x+.79*sin(.97*s)));
                        float light = pow(saturate(detail.b+.32*filament),2);
                        c *= float3(.28,.83,1.06);
                        c += float3(.29,.82,1)*(.038+.15*rim+.15*light+.067*filament);
                        c = whiteWater(c,detail,air+.16*rim+.14*light,.26+.42*air);
                        if (curtain)
                        {
                            c = lerp(c,WaterGlint*(.63+.5*detail.a),.32*air*air);
                            c = lerp(clear,c,saturate(i.surf.x*2.1));
                        }
                        else
                        {
                            // Faster aerated streaks overtake the surface
                            // highlights all the way to the splash.
                            float inner = .47*(i.label.x-1.29*_JetTravel);
                            float pressure = (1-cap)*(.31+.56*air);
                            c = outletWater(c,section,inner,pressure,detail.xy);
                            c *= lerp(float3(.16,.27,.41),1.,smoothstep(-.59,.07,i.label.x));
                        }
                        return half4(c,1);
                    }
                    if (_Spray>1.5)
                    {
                        // Signed height and entrained air belong to fixed
                        // positions in the lake. The two flanks can interfere.
                        float h = i.label.x;
                        float foam = i.label.y;
                        float slope = length(smoothN.xz);
                        float strength = smoothstep(.0016,.037,abs(h)+.076*slope+.041*foam);
                        clip(strength-.009);
                        float2 p = .32*i.pos.xz;
                        float4 detail = waterDetail(p+.024*smoothN.xz,_Clock*.62);
                        float crest = smoothstep(.003,.086,h+.016*foam);
                        float steep = smoothstep(.055,.54,slope);
                        float air = saturate(1.21*foam+crest*(.22+.52*steep));
                        float3 n = smoothN;
                        n.xz += detail.xy*strength*(.034+.089*air+.024*steep);
                        n = normalize(n);
                        // Measure the shift at the bed relative to undisturbed
                        // water. A flat patch must not shift or blur the floor.
                        float3 bent = refract(-v,n,1./1.333);
                        float3 flat = refract(-v,float3(0,1,0),1./1.333);
                        float3 shift = bent/max(.25,-bent.y)-flat/max(.25,-flat.y);
                        float bedDepth = max(0,.27+h);
                        float3 clear = behindWater(uv,projection*shift*bedDepth*strength);
                        float nv = saturate(dot(n,v));
                        float3 ray = reflect(-v,n);
                        float fresnel = .021+.979*pow(1-nv,5);
                        float3 pool = waterTransmission(clear,bedDepth);
                        float3 c = lerp(pool,lightField(ray),.035+.82*fresnel);
                        float sun = saturate(dot(ray,skySun()));
                        c += _MainLightColor.rgb*(3.4*pow(sun,172)+.21*pow(sun,27));
                        float glint = bell((ray.y-.09)*21.)+.58*bell((ray.y-.29+.047*detail.y)*32.);
                        c += WaterGlint*(.012+.38*glint+.061*crest*(.32+detail.a));
                        // Focus transmitted light on the bed, not on top of
                        // the white cap. Suppress it where a trough runs dry.
                        float focus = saturate(bedDepth*4.)*(.27+.61*steep+.38*crest);
                        c = whiteWater(c,detail,air,focus);
                        return half4(lerp(clear,c,strength),1);
                    }
                    if (i.label.x>3.5)
                    {
                        // Stretch a ragged white cap along each wall surge.
                        float2 p = i.pos.xz+float2(.66,.83)*i.pos.y;
                        float4 detail = waterDetail(.43*p,_Clock);
                        float3 n = normalize(smoothN+.18*float3(detail.x,detail.y,-detail.x*.73));
                        float strength = i.label.y;
                        float rim = smoothstep(3.61,4.13,i.label.x+.063*detail.y);
                        float3 clear = behindWater(uv,-projection*.18*n*strength);
                        float3 c = sprayLight(n,v,clear,.36+.88*strength);
                        c = whiteWater(c,detail,rim*(.73+.58*strength),.92*strength);
                        return half4(lerp(clear,c,saturate(1.65*strength)*(.54+.46*rim)),1);
                    }
                    if (i.label.x>2.5)
                    {
                        float3 clear = behindWater(uv,-projection*(.036*i.label.y)*smoothN);
                        float glint = bell((dot(smoothN,v)-.63)*6);
                        return half4(waterTransmission(clear,.13*i.label.y)+WaterGlint*(.045+.31*glint)*i.label.y,1);
                    }
                    if (i.label.x>.5)
                    {
                        // Tilt the detail plane through the vertical film and
                        // down onto the floor. No playhead or player transform
                        // can redirect an already detached sheet.
                        float2 p = i.pos.xz+float2(.66,.83)*i.pos.y;
                        float4 detail = waterDetail(.36*p,_Clock);
                        float3 folds = capillary(i.pos,_Clock);
                        float3 n = normalize(smoothN+.086*folds+.087*float3(detail.x,detail.y,-detail.x*.73));
                        float3 clear = behindWater(uv,-projection*.093*n);
                        float3 c = sprayLight(n,v,clear,.93);
                        float rim = 1.-saturate(dot(smoothN,v));
                        float edgeFlash = bell((dot(n,v)-.41+.055*detail.x)*11);
                        c += WaterGlint*(.014+.14*edgeFlash+.12*rim*rim);
                        float air = .87*i.label.y*(.54+.46*rim+.21*detail.y);
                        if (i.label.x>1.5)
                        {
                            float rimBand = smoothstep(.69,.988,i.label.y+.065*detail.x);
                            float pulse = saturate((i.label.x-2)*2.78);
                            c = lerp(c,waterTransmission(clear,1.31),.26*(1-rimBand));
                            air = rimBand*(.82+.42*rim+.21*detail.y)+pulse*(.18+.41*rimBand);
                        }
                        return half4(whiteWater(c,detail,air,.18+.59*i.label.y),1);
                    }
                    return dropLight(smoothN,v,uv,i.label.y,projection);
                }
                // Fine ripples travel with the two crests in material space,
                // so their direction follows the new silhouette as it turns.
                float3 p = i.local;
                // A dash can take over halfway through a manual morph.
                // Its new surface no longer carries the old crest's foam.
                float wave = 1-smoothstep(.05,.72,_DashForm);
                float surge = _Surge*wave;
                float2 surf = _Character.w>1.5 ? 0 : i.surf.xy * (saturate(_Surge*12.)*wave);
                float3 stream = p;
                stream.y = (abs(i.label.y-.5) - .49*_Travel)*5.5;
                stream.xz *= 1.0 - .23*surf.y;
                float3 w = capillary(p,_Clock);
                if (surge>0) w = lerp(w,capillary(stream,_Clock),saturate(.52*surge+.48*surf.y));
                // The thin rim traps air as the landing sheet turns over.
                float3 falling = float3(p.x,(i.pos.y+5.6*_Clock)*.24,p.z);
                if (_Cascade>0)
                    w = lerp(w,capillary(falling,_Clock*.37),_Cascade*smoothstep(.1,.4,i.pos.y));
                if (_DashForm>0 && _Character.w<.5)
                {
                    float3 jet = float3(p.xy,.32*(p.z+7*_Clock));
                    float agitation = lerp(.34,1.32,smoothstep(-.93,.35,-p.z));
                    w = lerp(w,capillary(jet,_Clock*.39)*agitation,_DashForm);
                }
                // Keep a travelling ripple on the comparatively still faces.
                float skin = _Phase*(1.-surge);
                float3 bump = TransformObjectToWorldDir(w,false)*(1.+.36*skin);
                float expression = _Character.w>1.5 ? 1 : 1-max(smoothstep(.32,.66,_JumpTuck),smoothstep(.31,.54,_DashForm));
                if (_Character.w > .5)
                {
                    // Longer currents pour down the flanks as the player
                    // moves, while fine crossing waves remain on the surface.
                    float3 flow = p;
                    flow.xz += _Current.xy*(.28*p.y)+.11*_Slosh.xy;
                    flow.y = .52*p.y+.43*_Clock+.104*_LiquidMotion.x+.13*_LiquidMotion.z;
                    flow.xz += .052*sin(7*p.zx+3.3*p.y+2.8*_Clock);
                    w = lerp(w,capillary(flow,_Clock*.47),.32+.44*_Current.z);
                    if (_JetLoad.x>0 && _Character.w<1.5)
                    {
                        // Drive the reflected streaks down the sides with
                        // the compression, independent of ground speed.
                        flow.y = .74*p.y+.117*_JetLoad.y;
                        flow.xz += _Facing.xz*(.28*p.y+.31*_Clock);
                        w = lerp(w,1.55*capillary(flow,_Clock*1.17),.83*_JetLoad.x);
                    }
                    bump = lerp(bump,w*(_Character.w > 1.5 ? .42 : 1.12+.34*_Slosh.z),expression);
                }
                // The colliding ridges carry entrained air for a moment.
                // Anchor the broken highlights to the mesh's moving current.
                float churn = smoothstep(.50,1.16,surf.y);
                float3 n = normalize(smoothN + bump*(.073+.010*surge+.050*surf.y+.044*churn));
                float nv = saturate(dot(n,v));
                float3 enter = refract(-v,n,1.0/1.333);
                float3 refl = reflect(-v,n);

                // Analytic second interface for the ball, gradually flattened
                // towards its local midplane as each cross section stretches.
                float3 radial = normalize(TransformObjectToWorldDir(p));
                float3 axis = TransformObjectToWorldDir(float3(0,1,0));
                float3 side = normalize(lerp(radial, n-axis*dot(n,axis)*lerp(.86,.25,surge), _Phase));
                side = normalize(lerp(side,n,max(_PlayerJump,_DashForm)));
                if (_Character.w > .5) side = normalize(lerp(smoothN,n,.68));
                float lengthInWater = max(.01,-2*dot(side,enter));
                float3 exitNormal = normalize(side + enter*lengthInWater + bump.zxy*(.051+.031*surge));
                float3 outgoing = refract(enter,-exitNormal,1.333);
                float tir = 1-step(.01,dot(outgoing,outgoing));
                float3 bounce = reflect(enter,exitNormal);
                outgoing = lerp(outgoing,bounce,tir);
                // Broad surface curvature bends the background. Much smaller
                // capillary waves mostly affect reflected light.
                float3 ray = refract(-v,normalize(lerp(smoothN,n,.11)),1./1.333);
                float thickness = lengthInWater*lerp(1.,.44,_Phase);
                if (_Character.w>.5) thickness = lengthInWater;
                if (_Character.w<1.5)
                {
                    float arm = _Character.w>.5 ? .36*_JumpArms : 0;
                    thickness *= max(1-_Contraction,arm)*lerp(1.,.21,_Cascade);
                }
                float3 shift = (ray+v)*thickness*.58;
                float clarity = _Clarity*(1-.42*tir);
                // The dash and jump both borrow the free drop mesh.
                bool showBubbles = _Character.w<.5 && _PlayerJump<.5 && _DashForm==0;
                float interior = (1-_Phase)*(1-_Cascade);
                float pockets = _AirPockets*interior*(1-smoothstep(.08,.5,_Contraction));
                float pixel = max(.001,length(fwidth(i.pos)));
                Pocket hit = (Pocket)0;
                if (showBubbles && pockets>.001 && _Filament<.5)
                {
                    hit = trappedAir(p,TransformWorldToObjectDir(ray),thickness,pixel);
                    hit.coverage *= pockets;
                    if (hit.coverage>0)
                    {
                        hit.normal = TransformObjectToWorldNormal(hit.normal);
                        float3 inAir = refract(ray,hit.normal,1.333);
                        shift += (inAir-ray)*hit.path*hit.coverage*.46;
                    }
                }
                float3 scene = behindWater(uv,projection*shift);
                float3 through = waterSky(outgoing);
                float3 reflection = lightField(refl);

                // Deforming the silhouette changes the ray displacement,
                // not the material. Use the free drop's optical path for
                // every form and for the handoff to the recovering skin.
                float depth = lengthInWater;
                float3 absorb = waterAbsorption(depth);
                float3 c = through*absorb + WaterScatter*depth;
                float liquid = max(0,depth-hit.coverage*hit.path);
                float3 transmitted = waterTransmission(scene,liquid);
                if (hit.coverage>0)
                {
                    // Beyond the critical angle an air pocket mirrors the
                    // surrounding water. Its centre still transmits the floor.
                    float cosI = saturate(-dot(ray,hit.normal));
                    float mirror = 1-smoothstep(.63,.69,cosI);
                    float3 reflected = reflect(ray,hit.normal);
                    float gleam = pow(saturate(dot(reflected,skySun())),42);
                    float3 silver = lightField(reflected)*.61+float3(.003,.017,.036);
                    float3 cavity = lerp(scene*float3(.89,1.,1.06),silver,mirror);
                    cavity += float3(.68,.94,1.)*(2.1*gleam+.49*bell((cosI-.665)*28));
                    transmitted = lerp(transmitted,cavity,hit.coverage);
                }
                c = lerp(c,transmitted,clarity);
                // Close to the edges, two nearby water-air interfaces
                // produce narrow white arcs against a darker interior.
                float lip = saturate(1.-abs(nv-.46)*2.4);
                c *= 1.-.20*lip*surge;
                float edge = 1-saturate(dot(smoothN,v));
                float fresnel = .021+.979*pow(1-nv,5);
                c += lightField(bounce)*float3(.04,.07,.085)*(edge+.09);
                c = lerp(c,reflection,saturate(fresnel + edge*.095));

                // Grazing paths focus on curved folds near the meniscus.
                float caustic = bell((dot(enter,exitNormal)-.695)*31);
                float current = dot(w,float3(.22,.45,.33));
                float streak = sin(27*p.x + 8*p.y + 4.5*w.x + _Clock*7.8);
                float fold = bell((nv-.52+.125*current)*46.);
                float breaking = (.21*surge+.68*surf.x+.31*surf.y)*(.57+.30*streak)*(.014+fold+caustic);
                breaking += surf.x*(.065+.14*edge+.22*bell((nv-.33+.048*current)*13.));
                float ripple = sin(91*p.z+68*p.y+3.4*w.x+2.7*w.z-_Clock*14.3);
                float lace = smoothstep(.21,1.08,w.x*.65+w.y*.39-w.z*.31+.54*ripple);
                breaking += churn*(.043+.29*lace+.11*edge);
                breaking += .18*saturate(surf.x)*lace*(1.0+edge);
                c += WaterGlint*(.39*breaking);
                float meniscus = bell((nv-.32+.055*current)*38);
                c += WaterRim*(caustic*(.16 + .28*edge) + meniscus*.28 + .09*pow(edge,3));
                c += reflection * (.045+.16*edge) * saturate(.6+current);
                c += sunScatter(n,v,outgoing,exitNormal,absorb,depth,w,tir,edge)*(1-.68*clarity);
                // Limit broad milky reflections head-on while retaining the
                // sky and caustics around the silhouette and breaking waves.
                float window = smoothstep(.125,.61,nv)*(1-.51*saturate(surf.y+surf.x));
                c = lerp(c,transmitted,clarity*window*lerp(.65,.82,hit.coverage));
                if (_Character.w<1.5)
                {
                    float path = saturate(.34*liquid+.23);
                    c = lerp(c,c*float3(.28,.86,1.1)+float3(.002,.059,.143),path);
                    c += WaterRim*bell((nv-.41+.035*current)*18.)*(.05+.16*edge);
                }
                // A thin dark band just inside the grazing highlight separates
                // the water from a bright background.
                float contour = bell((nv-.19)*10);
                c *= 1.-.65*contour;
                c += WaterGlint*.36*bell((nv-.09)*23);
                if (_DashForm>0 && _Character.w<.5)
                {
                    // Leave the nose glassy. Fine lines of entrained air
                    // brighten only the folds drawn out behind it.
                    float tail = smoothstep(-.78,1.15,-p.z);
                    float glint = bell(12*(nv-.47+.13*w.y+.06*w.x));
                    float silver = smoothstep(.39,1.28,.53*w.y+.31*w.z+.67*lace);
                    c += WaterGlint*_DashForm*(.062*edge+tail*(.104*silver+.22*glint+.061*edge));
                    // Longitudinal flow, confined to the stretched tail.
                    float2 jetUV = float2(p.x+.68*p.y,.32*(p.z+6.2*_Clock));
                    float4 detail = waterDetail(.71*jetUV,_Clock);
                    float jetAir = _DashForm*tail;
                    c = whiteWater(c,detail,jetAir*(.26+.44*edge+.26*silver),jetAir*.76);
                }
                if (_Character.w<.5 && surge>0)
                {
                    float4 detail = waterDetail(.44*p.xz+.17*p.y,_Clock);
                    float front = saturate(.69*surf.x+.36*surf.y);
                    c = whiteWater(c,detail,front,.78*front);
                }
                if (_Character.w>.5 && _Character.w<1.5)
                {
                    // Moving folds catch the same light, with no extra dye
                    // during takeoff, rebound or a hit against a wall.
                    float streaks = bell(8.7*(nv-.54+.17*w.y+.066*w.x));
                    float energy = .15+.12*_Current.z+.18*_Slosh.z+.14*abs(_LiquidMotion.y)+.29*_JetLoad.x;
                    c += WaterGlint*streaks*(.19+lace)*energy*.41;
                    if (_Spin.z>0)
                    {
                        float2 radial = p.xz*rsqrt(.04+dot(p.xz,p.xz));
                        float helix = 7.4*p.y-9*_Clock+.11*w.y;
                        float roll = dot(radial,float2(cos(helix),sin(helix)));
                        float thread = smoothstep(.73,.99,roll+.07*lace);
                        c += WaterGlint*_Spin.z*(.21*thread+.11*edge+.07*streaks);
                    }
                    // A slower current carries tiny air pockets up through
                    // the belly. Keep these off the face and the outer edge.
                    float clearCore = smoothstep(.32,.76,nv)*(1-smoothstep(.46,1.12,abs(p.y+.23)));
                    float2 drift = float2(dot(p.xz,float2(.81,.59)),p.y);
                    drift += float2(.12*sin(4.*p.y+1.9*_Clock),-.35*_Clock-.055*_LiquidMotion.x);
                    float lightBand = bell(2.35*sin(3.7*drift.y+1.6*drift.x+.46*w.z));
                    c += WaterGlint*.012*clearCore*(.39+lightBand)*(.55+energy);
                    c = bubbles(c,4.1*drift+.085*w.xz,clearCore*(.19+.66*energy)*expression);
                }
                float spine = bell(i.label.x * 39) * smoothstep(.29,.4,i.label.y)*_Spine;
                c += WaterRim*spine*(.57+.26*current);
                if (showBubbles)
                {
                    float2 waterUV = float2(p.x,i.label.y*lerp(3.22,7.45,_Phase)) + .033*w.xy;
                    float air = saturate(.24*surge+.55*surf.y+.33*surf.x);
                    float mask = smoothstep(.12,.53,nv);
                    c = bubbles(c, waterUV*9.2 - float2(0,_Clock*1.13),mask*(.19+.61*air));
                    c = bubbles(c, waterUV*18.7 - float2(0,_Clock*2.53),mask*(.14+.59*air));
                }
                if (_Cascade>0)
                {
                    // A full disc has no radial UV seam. The same water goes
                    // over the edge of a platform without losing its foam.
                    float4 detail = waterDetail(.67*i.label+.032*w.xz,_Clock);
                    float radius = length(i.label);
                    float rim = smoothstep(.70,.994,radius+.066*detail.x);
                    float pressure = saturate(_Breakage);
                    float crest = saturate(1.9*i.local.y);
                    float air = pressure*rim*(.85+.18*edge+.26*crest+.27*detail.y);
                    float glints = pow(saturate(.58*w.x+.49*lace),5);
                    c += WaterGlint*(.074*edge+.19*glints+.082*lace*rim);
                    c = whiteWater(c,detail,air,pressure*(.19+.88*rim));
                }
                // Different optical depths keep the expression legible while
                // still carrying the sky and moving caustics.
                if (_Character.w > 2.5)
                {
                    float3 eye = c*float3(.018,.045,.088) + float3(.001,.009,.026);
                    eye += float3(.15,.57,.91)*(.48*pow(edge,4) + .22*caustic);
                    float3 localEye = (p-_EyeCenter.xyz)*_EyeCenter.w;
                    float x = dot(localEye,_EyeRight);
                    float2 iris = float2((x-sign(x)*.10617)/.0333,dot(localEye,_EyeUp)/.0514);
                    float2 mark = iris-float2(-.26,.37);
                    float catchLight = exp2(-14*dot(mark,mark));
                    float3 eyeLight = normalize(v+float3(-.25,.16,.12));
                    float shine = pow(saturate(dot(smoothN,eyeLight)),47);
                    eye += WaterGlint*(.12*shine+.69*catchLight)*(1-_Balance.w);
                    c = eye;
                }
                else if (_Character.w > 1.5)
                {
                    // Keep the eyes crisp as the cheek takes on more of
                    // the moving water's colour in a dash.
                    float rush = smoothstep(.16,.86,_DashForm);
                    c = lerp(.71,.84,rush)*c+WaterGlint*(.44-.26*edge)*(1-.39*rush);
                }
                c *= lerp(1.,float3(.045,.105,.19),i.cavity);
                if (_Filament > .5) c = WaterGlint;
                return half4(c,1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "PlayerMask"
            Tags { "LightMode"="PlayerMask" }
            ZTest Always
            ZWrite Off
            Blend One One
            BlendOp Max
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex WaterVertex
            #pragma fragment Visibility
            TEXTURE2D_X_FLOAT(_PlayerSceneDepth);

            float EyeDistance(float z)
            {
                return IsPerspectiveProjection() ? LinearEyeDepth(z,_ZBufferParams) : LinearDepthToEyeDepth(z);
            }

            half Visibility(WaterPoint i) : SV_Target
            {
                // 0 outside, .5 behind scenery, 1 visible. Max lets any visible
                // surface win. Allow a little penetration at planted feet.
                float scene = EyeDistance(LOAD_TEXTURE2D_X(_PlayerSceneDepth,uint2(i.clip.xy)).r);
                return EyeDistance(i.clip.z) > scene+.08 ? .5 : 1;
            }
            ENDHLSL
        }
        Pass
        {
            Name "PlayerOutline"
            Tags { "LightMode"="PlayerOutline" }
            Cull Off
            ZTest Always
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Outline
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            // Measure the edge of the entire player, including the visible
            // portion. A wall crossing the body must not draw a line across it.
            half Edge(float2 uv, float radius)
            {
                const float2 directions[4] = {
                    float2(1,0), float2(0,1), float2(.7071,.7071), float2(.7071,-.7071)
                };
                half inside = 1;
                [unroll] for (int j=0; j<4; j++)
                {
                    float2 delta = directions[j]*radius*_BlitTexture_TexelSize.xy;
                    inside = min(inside,SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_LinearClamp,uv+delta,0).r);
                    inside = min(inside,SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_LinearClamp,uv-delta,0).r);
                }
                return 1-saturate(2*inside);
            }

            half4 Outline(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                half mask = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_PointClamp,uv,0).r;
                clip(.25-abs(mask-.5));
                float scale = max(.65,_ScaledScreenParams.y/1080.);
                // A dark inner rim keeps the bright stroke distinct from the grid.
                half rim = Edge(uv,4.5*scale);
                half glint = Edge(uv,2.85*scale);
                return half4(lerp(half3(.002,.025,.065),half3(.4,2.35,3.45),glint),rim*.97);
            }
            ENDHLSL
        }
    }
}
