using System;
using System.Collections.Generic;
using UnityEngine;

namespace SerializedInterfaceField.Samples
{
    public interface IExampleAction
    {
        void Run();
    }

    public sealed class InterfaceReferenceExample : MonoBehaviour
    {
        [SerializeField] private IExampleAction single = null;
        [SerializeField] private IExampleAction[] array = Array.Empty<IExampleAction>();
        [SerializeField] private List<IExampleAction> list = new();

        [SerializeInterfaceDictionary]
        [DictionaryDisplay(keyLabel = "Name", valueLabel = "Action")]
        private Dictionary<string, IExampleAction> actionsByName = new();

        [SerializeInterfaceDictionary]
        private Dictionary<IExampleAction, string> namesByAction = new();

        [ContextMenu("Check Restored References")]
        private void CheckRestoredReferences()
        {
            single?.Run();
            Debug.Log(
                $"Array: {array?.Length ?? 0}, list: {list?.Count ?? 0}, " +
                $"actions by name: {actionsByName?.Count ?? 0}, names by action: {namesByAction?.Count ?? 0}.",
                this);
        }
    }
}
