using UnityEngine;

namespace WhatWaterBecomes
{
    // An additive pose. Heading, collisions and ballistic motion stay on the
    // controller. Only the skin, its expression and the two outlets turn.
    internal struct WaterSpin
    {
        const float Duration = .5f;
        public const float SpreadTime = .085f;
        const int Turns = 3;
        const float Recovery = .46f;
        const float Tau = 2*Mathf.PI;
        public const float Period = Duration/Turns;
        public const float AngularSpeed = Tau*(Turns/Duration);
        // Avoid carrying a fractional tick into the next turn at high FPS.
        double elapsed;
        public float Age => (float)elapsed;
        public float End { get; private set; }
        public float Amount { get; private set; }
        public float Rig => Mathf.SmoothStep(0,1,Amount/.57f);
        public float Rebound { get; private set; }
        public bool Turning => Age<End;
        public Vector3 center, right;
        Vector3 bodyRight;
        float initial, residual, headingLag;

        static float Phase(float age) => Tau*Mathf.Repeat(age*(Turns/Duration),1);

        public Vector4 Surface
        {
            get
            {
                if (!Turning) return new Vector4(1,0,Amount,0);
                float a = Phase(Age)+headingLag*Mathf.Deg2Rad;
                return new Vector4(Mathf.Cos(a),Mathf.Sin(a),Amount,1);
            }
        }

        public void Step(bool pressed, float dt, float tempo)
        {
            // Extend the current clock on a late tap. This keeps the hands
            // and the release stream continuous across the last turn.
            if (pressed && Turning)
            {
                if (Age>=End-.12f) End += Duration;
            }
            else if (pressed)
            {
                initial = Amount;
                residual = Rebound;
                End = Duration;
                elapsed = 0;
            }
            if (End<=0) return;
            elapsed += dt;
            if (System.Math.Abs(elapsed-End)<1e-6) elapsed = End;
            float t = Mathf.Max(0,Age-End)*tempo;
            if (t>=Recovery)
            {
                this = default;
                return;
            }
            float load = Mathf.SmoothStep(initial,1,Mathf.Min(Age,End)/SpreadTime);
            Amount = load*(1-Mathf.SmoothStep(0,1,t/.135f));
            // Damped vertical compression with the same time scale and
            // volume-preserving cross section as a landing.
            Rebound = residual*(1-Mathf.SmoothStep(0,1,Age/.08f))
                    - .34f*Mathf.Sin(25*t)*Mathf.Exp(-7.8f*t)*(1-Mathf.SmoothStep(0,1,(t-.29f)/.17f));
        }

        // A manual form change releases at the next whole revolution.
        public void Release()
        {
            if (Turning) End = Mathf.Ceil(Age*(Turns/Duration))*Period;
        }

        public void Follow(Vector3 pivot, Vector3 axis, float dt)
        {
            center = pivot;
            bodyRight = axis;
            // BeginDash can reverse the motor instantly. Ease only that
            // extra heading change, paying it back by the final revolution.
            float gap = Age<=dt || !Turning ? 0 : Vector3.SignedAngle(axis,right,Vector3.up);
            float catchUp = Mathf.Abs(gap)*dt/Mathf.Max(.0001f,End-Age+dt);
            headingLag = Mathf.MoveTowards(gap,0,Mathf.Max(1200*dt,catchUp));
            right = Quaternion.AngleAxis(headingLag,Vector3.up)*axis;
        }

        // The spine of each arm trails the shoulder more towards the wrist.
        // Both the skinned hand and the sub-frame spray sample this curve.
        static Vector3 Offset(Vector3 axis, int side, float u, float age)
        {
            float radius = 1.04f+u*(.56f+.025f*Mathf.Sin(15*age+side));
            float height = -.14f+u*(.095f*u+.053f*side*Mathf.Sin(17*age)+.028f*Mathf.Sin(24*age+u*4));
            var trail = Vector3.Cross(Vector3.up,axis)*(.17f*u*u);
            return side*(axis*radius-trail)+Vector3.up*height;
        }

        public Vector3 Arm(int side, float u) => center+Offset(bodyRight,side,u,Age);

        public static Vector3 Tip(Vector3 origin, Vector3 axis, int side, float age)
        {
            float a = Phase(age);
            var radial = axis*Mathf.Cos(a)+Vector3.Cross(Vector3.up,axis)*Mathf.Sin(a);
            return origin+Offset(radial,side,1,age);
        }
    }
}
