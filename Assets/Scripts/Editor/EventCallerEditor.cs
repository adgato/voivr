using Test;
using UnityEditor;
using UnityEngine;

namespace Editor
{
    [CustomEditor(typeof(EventCaller))]
    public class EventCallerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            base.OnInspectorGUI();
            if (GUILayout.Button("Invoke"))
            {
                GL.Flush();
                Graphics.ClearRandomWriteTargets();
                ((EventCaller)target).Invoke();
            }
        }
    }
}