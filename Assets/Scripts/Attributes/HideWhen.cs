using UnityEngine;

namespace Attributes
{
    public enum Boolean
    {
        False,
        True
    }
    
    public class HideWhen : PropertyAttribute
    {
        /// <summary>
        /// The enumeration should not have custom values.
        /// </summary>
        public string enumFieldName;
        public int matches;
    }
    public class ShowWhen : PropertyAttribute
    {
        /// <summary>
        /// The enumeration should not have custom values.
        /// </summary>
        public string enumFieldName;
        public int matches;
    }

    public class ReadOnlyWhen : PropertyAttribute
    {
        /// <summary>
        /// The enumeration should not have custom values.
        /// </summary>
        public string enumFieldName;

        public int matches;
    }
}

