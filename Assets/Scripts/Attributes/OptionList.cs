using UnityEngine;

namespace Attributes
{
    /// <summary>
    /// A dynamic enumeration attribute. Should be used on <c>int</c> or <c>int[]</c> fields.
    /// </summary>
    public class OptionList : PropertyAttribute
    {
        /// <summary>
        /// The name of an array of strings.
        /// </summary>
        public string OptionsName;
        public bool Flags = false;
    }
}
