using UnityEngine;

namespace WhatWaterBecomes
{
    // Lowest stretching mode of a free drop. Solve in log height so a
    // compression and its inverse trade exactly the same amount of water.
    // The controller remains ballistic, including during the little rebound.
    [System.Serializable]
    internal sealed class WaterBounce
    {
        [SerializeField, Range(.72f,1.4f), Tooltip("Restoring stiffness of the water surface.")]
        float surfaceTension = 1;
        [SerializeField, Range(.65f,1.6f), Tooltip("Damping of the oscillation and spray.")]
        float viscosity = 1;
        [SerializeField, Range(0,1.3f), Tooltip("Pressure of the thin gas film under the falling drop.")]
        float airCushion = 1;

        const float ReferenceSpeed = 9.26f;
        float strain, rate, loadTime, thrust, contactPressure;
        // Display strain. The dash can override it after Advance without
        // feeding a pose back into the spring's strain or velocity.
        public float Stretch { get; set; }
        public float Taper { get; private set; }
        public float Pressure { get; private set; }
        public float Fall { get; private set; }
        public float Lift { get; private set; }
        public float Impact { get; private set; }
        public float SprayScale => Mathf.Sqrt(Impact/Mathf.Sqrt(viscosity));
        public float Tempo => Mathf.Sqrt(surfaceTension);

        public void Reset()
        {
            strain = rate = loadTime = thrust = contactPressure = 0;
            Stretch = Taper = Pressure = Fall = Lift = Impact = 0;
        }

        // Exact solution of x'' + 2*d*x' + k*x = 0 between impulses.
        // The tuning ranges keep the mode underdamped even at high viscosity.
        void Relax(float dt)
        {
            if (dt<=0 || (strain==0 && rate==0)) return;
            float d = 5.35f*viscosity;
            float w = Mathf.Sqrt(378*surfaceTension-d*d);
            float s = Mathf.Sin(w*dt), c = Mathf.Cos(w*dt), decay = Mathf.Exp(-d*dt);
            float b = (rate+d*strain)/w;
            float next = (strain*c+b*s)*decay;
            rate = (b*c-strain*s)*(w*decay)-d*next;
            strain = next;
            if (Mathf.Abs(strain)<.0003f && Mathf.Abs(rate)<.005f) strain = rate = 0;
        }

        // Dynamic pressure elongates the falling drop. The gas film brakes
        // its lower pole first, moving the bulge outwards before contact.
        float FallLoad(float speed, float pressure) =>
            .435f*speed*speed/(1+.22f*(surfaceTension-1)) - .33f*pressure;

        float Cushion(WaterPlayer player, float speed) =>
            airCushion*speed*player.FilmSupport(.1f+.48f*speed);

        public void Advance(WaterPlayer player, bool playable, bool launched, float dt)
        {
            if (!playable || !player.isActiveAndEnabled)
            {
                Reset();
                return;
            }
            bool flying = player.JumpProgress>=0 && player.JumpProgress<1;
            // Retain the loaded underside across an immediate second jump.
            float release = flying && player.VerticalSpeed>0 ? Mathf.Exp(-36*dt) : 0;
            if (launched)
            {
                // Keep a buffered jump's compression, but don't stack two
                // full impacts. Release even when a frame spans the preload.
                float speed = Mathf.Clamp(player.LaunchSpeed/ReferenceSpeed,.45f,1.25f);
                float loaded = Mathf.Clamp01(-strain/.64f);
                strain = Mathf.Clamp(strain,-.64f,.21f);
                rate = Mathf.Clamp(rate*.22f,-3,3)-17.4f*speed*(1-loaded);
                loadTime = (.051f-.026f*loaded)/Tempo;
                thrust = (19.6f-4.6f*loaded)*speed;
                Impact = contactPressure = 0;
            }
            if (loadTime>0)
            {
                float step = Mathf.Min(loadTime,dt);
                Relax(step);
                dt -= step;
                loadTime -= step;
                if (loadTime<=0) rate += thrust;
            }
            if (player.LandedHard && dt>0)
            {
                float after = Mathf.Min(dt,player.ImpactAge);
                Relax(dt-after);
                Impact = Mathf.Clamp(player.ImpactSpeed/ReferenceSpeed,.25f,1.35f);
                contactPressure = player.JumpProgress==1 ? Cushion(player,Impact) : 0;
                if (player.JumpProgress==1)
                    strain += FallLoad(Impact,contactPressure);
                // The collision reverses the lower surface while the upper
                // mass still travels down. Lost energy feeds the radial sheet.
                rate = Mathf.Min(0,rate*.35f)-22.6f*Impact;
                dt = after;
                loadTime = 0;
            }
            Relax(dt);

            float extension = strain;
            Pressure *= release;
            Taper = Mathf.Min(0,Taper)*release;
            Fall = Lift = 0;
            if (flying)
            {
                // The loose water catches the core at the apex, spreads
                // across it, then draws out behind the falling drop.
                float phase = player.JumpProgress;
                extension += .105f*LiquidSurface.Pulse(.08f,.18f,.3f,phase)
                           - .195f*LiquidSurface.Pulse(.34f,.49f,.62f,phase)
                           + .126f*LiquidSurface.Pulse(.53f,.665f,.81f,phase);
                Fall = Mathf.Clamp(-player.VerticalSpeed/ReferenceSpeed,0,1.35f);
                if (Fall>0)
                {
                    Pressure = Cushion(player,Fall);
                    extension += FallLoad(Fall,Pressure);
                    Taper = -.32f*Mathf.Min(1,Fall);
                }
                else
                {
                    float rise = Mathf.Clamp01(player.VerticalSpeed/ReferenceSpeed);
                    Taper += .34f*rise*Mathf.Clamp01(strain*2.4f);
                }
            }
            else if (player.LandingAge>=0)
            {
                float t = player.LandingAge*Tempo;
                Pressure = contactPressure*(1-Mathf.SmoothStep(0,1,t/.092f));
                // The trailing tip is still moving when the underside stops.
                float settle = 1-Mathf.SmoothStep(0,1,t/.083f);
                Fall = Impact*settle;
                Taper = -.32f*Mathf.Min(1,Impact)*settle;
                Lift = Mathf.Max(0,strain)*.65f*Mathf.SmoothStep(0,1,(t-.12f)/.08f);
            }
            Stretch = Mathf.Exp(Mathf.Clamp(extension,-.825f,.48f))-1;
        }
    }
}
