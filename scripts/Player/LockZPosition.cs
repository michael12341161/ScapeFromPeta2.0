using UnityEngine;

public class LockZPosition : MonoBehaviour
{
    public float zPosition = 0f; // Keep Z at 0

    void Update()
    {
        Vector3 pos = transform.position;
        pos.z = zPosition;
        transform.position = pos;
    }
}
