using System;
using UnityEngine;

namespace SerializedInterfaceField
{
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = true)]
    public class SerializedInterfaceFieldAttribute : PropertyAttribute
    {
        public string InspectorName { get; }

        public SerializedInterfaceFieldAttribute(string inspectorName)
            : this(inspectorName, true)
        {
        }

        public SerializedInterfaceFieldAttribute(
            string inspectorName, bool applyToCollection)
            : base(applyToCollection)
        {
            InspectorName = inspectorName;
        }
    }
}