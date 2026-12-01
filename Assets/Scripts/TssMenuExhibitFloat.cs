using UnityEngine;

public sealed class TssMenuExhibitFloat : MonoBehaviour
{
    public float height = .08f;
    public float speed = 1.25f;
    public float turnDegreesPerSecond = 14f;
    Vector3 origin;
    bool focused;
    public void SetFocus(bool value) { focused = value; }
    void Awake() { origin = transform.localPosition; }
    void Update()
    {
        transform.localPosition = origin + Vector3.up * (Mathf.Sin(Time.time * speed + transform.GetSiblingIndex()) * height * (focused ? 1.8f : 1f));
        transform.Rotate(0f, turnDegreesPerSecond * (focused ? 1.8f : 1f) * Time.deltaTime, 0f, Space.Self);
    }
}
