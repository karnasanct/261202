using Game.Simulation.Core;
using UnityEngine;

namespace Game.Simulation.Unity
{
    public sealed class BootstrapIndicator : MonoBehaviour
    {
        private readonly BootstrapCheckpoint checkpoint = new BootstrapCheckpoint();

        public string SceneName => checkpoint.SceneName;
        public string IndicatorName => checkpoint.IndicatorName;
    }
}
