using UnityEngine;

namespace Game.Simulation.Unity
{
    public sealed class ResidentPresentation : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private Transform heading;
        [SerializeField] private string sourceKind;
        private static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        private static readonly int Walk = Animator.StringToHash("Base Layer.Walk");
        private static readonly int Run = Animator.StringToHash("Base Layer.Run");
        private static readonly int Gather = Animator.StringToHash("Base Layer.Gather");
        private static readonly int Rate = Animator.StringToHash("Rate");
        private int current;
        private float gatherUntil;

        public string SourceKind => sourceKind;
        public Renderer[] Renderers { get; private set; }
        public Quaternion Facing => heading.rotation;
        public float RealizedSpeed { get; private set; }
        public string Motion => current == Walk ? "Walk" : current == Run ? "Run" : current == Gather ? "Gather" : "Idle";

        public void Bind(Animator value, Transform yaw, string source)
        {
            animator = value;
            heading = yaw;
            sourceKind = source;
        }

        private void Awake()
        {
            Renderers = GetComponentsInChildren<Renderer>();
            animator.applyRootMotion = false;
        }

        public void Present(Vector3 displacement, float seconds, bool gathered, bool reset)
        {
            displacement.y = 0;
            RealizedSpeed = seconds > 0 ? displacement.magnitude / seconds : 0;
            int next = Idle;
            float rate = 1;
            if (reset)
                gatherUntil = 0;
            if (RealizedSpeed > 0.04f)
            {
                heading.rotation = Quaternion.LookRotation(displacement);
                gatherUntil = 0;
                next = RealizedSpeed > 1.8f ? Run : Walk;
                rate = Mathf.Clamp(RealizedSpeed / (next == Run ? 2.05f : 1.4f), 0.45f, 1.35f);
            }
            else if (gathered && Time.unscaledTime >= gatherUntil && animator.HasState(0, Gather))
            {
                animator.Play(Gather, 0, 0);
                animator.Update(0);
                gatherUntil = Time.unscaledTime + Mathf.Max(0.1f, animator.GetCurrentAnimatorStateInfo(0).length - 0.1f);
                current = Gather;
            }
            if (Time.unscaledTime < gatherUntil)
                next = Gather;

            animator.SetFloat(Rate, rate);
            if (next == current)
                return;
            animator.CrossFadeInFixedTime(next, 0.10f);
            current = next;
        }
    }
}
