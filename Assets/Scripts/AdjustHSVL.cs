using System;
using Interaction;
using UnityEngine;

public class AdjustHSVL : MonoBehaviour
{
    private static readonly int _AdjustHsvPid = Shader.PropertyToID("_AdjustHSV");
    [SerializeField] private GrabbableSlider hueAdjust;
    [SerializeField] private GrabbableSlider satAdjust;
    [SerializeField] private GrabbableSlider valAdjust;
    [SerializeField] private ComputeShader target;

    private void Start()
    {
        target.SetVector(_AdjustHsvPid, new Vector3(hueAdjust.value, satAdjust.value, valAdjust.value));
    }

    private void Update()
    {
        if (hueAdjust.HasChanged() || satAdjust.HasChanged() || valAdjust.HasChanged())
            target.SetVector(_AdjustHsvPid, new Vector3(hueAdjust.value, satAdjust.value, valAdjust.value));
    }
}