using System;
using UnityEngine;

public sealed class ClockTimeController : MonoBehaviour
{
    [SerializeField] private Transform hourHandPivot;
    [SerializeField] private Transform minuteHandPivot;
    [SerializeField] private float hourHandOffsetDegrees = 36f;
    [SerializeField] private float minuteHandOffsetDegrees = -78f;

    private void Update()
    {
        var time = DateTime.Now;
        var minuteAngle = (time.Minute + time.Second / 60f) * 6f + minuteHandOffsetDegrees;
        var hourAngle = ((time.Hour % 12) + time.Minute / 60f) * 30f + hourHandOffsetDegrees;

        if (hourHandPivot)
            hourHandPivot.localRotation = Quaternion.Euler(-hourAngle, 0f, 0f);

        if (minuteHandPivot)
            minuteHandPivot.localRotation = Quaternion.Euler(-minuteAngle, 0f, 0f);
    }
}
