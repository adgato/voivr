#if (UNITY_EDITOR) 

using UnityEditor;
using UnityEngine;
using System.Collections.Generic;
using Attributes;

namespace UtilLibrary.Attributes.Editor
{
    [CustomPropertyDrawer(typeof(OptionList))]
    public class OptionListDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            OptionList optionList = (OptionList)attribute;
            
            // Find the options property by searching through parent scopes
            SerializedProperty optionsProperty = FindPropertyInParentScopes(property, optionList.OptionsName);
            
            if (optionsProperty == null)
            {
                UnityEngine.Debug.LogWarning($"Could not find property '{optionList.OptionsName}' in any parent scope of '{property.propertyPath}'");
                EditorGUI.PropertyField(position, property, label);
                return;
            }
            
            string[] options = new string[optionsProperty.arraySize];
            for (int i = 0; i < options.Length; i++)
                options[i] = i + ": " + optionsProperty.GetArrayElementAtIndex(i).stringValue;

            property.intValue = Mathf.Clamp(property.intValue, 0, options.Length - 1);
            property.intValue = optionList.Flags 
                ? EditorGUI.MaskField(position, label, property.intValue, options) 
                : EditorGUI.Popup(position, label.text, property.intValue, options);
        }
        
        // Searches through all parent scopes to find the property
        private SerializedProperty FindPropertyInParentScopes(SerializedProperty property, string propertyName)
        {
            // Try at current level first
            string currentPath = property.propertyPath;
            string sameLevelPath = currentPath.Replace(property.name, propertyName);
            
            SerializedProperty result = property.serializedObject.FindProperty(sameLevelPath);
            if (result != null)
                return result;
            
            // Then try at root level
            result = property.serializedObject.FindProperty(propertyName);
            if (result != null)
                return result;
                
            // Now try in all parent scopes
            string[] pathParts = currentPath.Split('.');
            List<string> parts = new List<string>(pathParts);
            
            // Start with the full path minus the property name
            while (parts.Count > 0)
            {
                // Remove the last part (either property name or "data[x]" if in array)
                if (parts.Count >= 2 && 
                    parts[parts.Count - 2] == "Array" && 
                    parts[parts.Count - 1].StartsWith("data["))
                {
                    // For array elements, remove both "data[x]" and "Array"
                    parts.RemoveRange(parts.Count - 2, 2);
                }
                else
                {
                    // Regular property, just remove the last part
                    parts.RemoveAt(parts.Count - 1);
                }
                
                // If there's nothing left, we've checked all scopes
                if (parts.Count == 0)
                    break;
                
                // Try at this parent level
                string parentPath = string.Join(".", parts);
                string tryPath = parentPath + "." + propertyName;
                
                result = property.serializedObject.FindProperty(tryPath);
                if (result != null)
                    return result;
            }
            
            // If we get here, the property wasn't found in any parent scope
            return null;
        }
    }
}

#endif