using UnityEngine;

namespace HighwayHeat
{
    public sealed class RunnerMotion
    {
        public const float StandingHeight = 1.68f;
        public const float SlidingHeight = 0.66f;
        const float Gravity = 19.62f;
        const float LaneChangeTime = 0.15f;
        const float SlideSeconds = 0.82f;

        int targetLane, previousLane;
        float lateralVelocity;
        float verticalVelocity;
        const float CruiseAltitude = 4.4f;
        float slideLeft;
        float liftVelocity;
        bool flight, flightTransition;
        public bool Flying => flightTransition;
        public float LaneOffset { get; private set; }
        public float LateralVelocity => lateralVelocity;
        public float Height { get; private set; }
        public bool Grounded => Height <= 0f;
        public bool Sliding => slideLeft > 0f;
        public float BodyHeight => Sliding ? SlidingHeight : StandingHeight;

        public void SwitchLane(int direction)
        {
            previousLane = targetLane;
            targetLane = Mathf.Clamp(targetLane + direction, -1, 1);
        }

        // Pushes the runner back to the lane it came from after clipping the side of an obstacle.
        public void Bounce()
        {
            int from = targetLane;
            targetLane = previousLane;
            previousLane = from;
        }

        public bool Jump(float apex = 1.58f)
        {
            if (Flying || !Grounded || Sliding) return false;
            verticalVelocity = launchVelocity = Mathf.Sqrt(2f * Gravity * apex);
            return true;
        }

        float launchVelocity;
        // 0 at take-off, 1 on landing: drives the motorcycle's mid-air flip.
        public float AirProgress => Grounded || Flying || launchVelocity <= 0f ? 0f
            : Mathf.Clamp01((launchVelocity - verticalVelocity) / (2f * launchVelocity));

        public void SetFlight(bool enabled)
        {
            flight = enabled;
            if (enabled)
            {
                flightTransition = true;
                slideLeft = 0f;
            }
        }

        public void Slide()
        {
            if (Flying) return;
            if (!Grounded)
                verticalVelocity = Mathf.Min(verticalVelocity, -10f);
            slideLeft = SlideSeconds;
        }

        public bool Tick(float dt)
        {
            LaneOffset = Mathf.SmoothDamp(LaneOffset, targetLane * HighwayRoute.LaneWidth,
                ref lateralVelocity, LaneChangeTime, 26f, dt);
            slideLeft = Mathf.Max(0f, slideLeft - dt);
            if (Flying)
            {
                float target = flight ? CruiseAltitude : 0f;
                Height = Mathf.SmoothDamp(Height, target, ref liftVelocity, 0.22f, 9f, dt);
                verticalVelocity = 0f;
                if (!flight && Height < 0.03f)
                {
                    Height = 0f;
                    liftVelocity = 0f;
                    flightTransition = false;
                    return true;
                }
                return false;
            }

            if (Grounded && verticalVelocity <= 0f) return false;
            Height += verticalVelocity * dt - 0.5f * Gravity * dt * dt;
            verticalVelocity -= Gravity * dt;
            if (Height > 0f) return false;
            Height = verticalVelocity = 0f;
            return true;
        }
    }
}
