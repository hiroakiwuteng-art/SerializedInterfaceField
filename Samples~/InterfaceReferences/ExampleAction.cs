using UnityEngine;

namespace SerializedInterfaceField.Samples
{
    public sealed class ExampleAction : MonoBehaviour, IExampleAction
    {
        public void Run()
        {
            Debug.Log("The interface reference was restored.", this);
        }
    }
}
