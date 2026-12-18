using UnityEngine;

public class SimpleParametricCharacter : MonoBehaviour
{
    [Header("Body Parameters")]
    public float height = 1.8f;
    public float shoulderWidth = 0.4f;
    public float hipWidth = 0.3f;

    void Start()
    {
        GenerateBasicSkeleton();
    }

    void GenerateBasicSkeleton()
    {
        // Create spine (just a capsule for now)
        GameObject spine = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        spine.transform.parent = transform;
        spine.transform.localScale = new Vector3(0.2f, height / 2, 0.2f);
        spine.transform.position = transform.position + Vector3.up * height / 2;

        // Create shoulders (cubes)
        GameObject leftShoulder = GameObject.CreatePrimitive(PrimitiveType.Cube);
        leftShoulder.transform.parent = spine.transform;
        leftShoulder.transform.localScale = new Vector3(shoulderWidth, 0.1f, 0.1f);
        leftShoulder.transform.position = spine.transform.position + Vector3.up * (height / 3) + Vector3.left * shoulderWidth / 2;

        // Create hips (cubes)
        GameObject hips = GameObject.CreatePrimitive(PrimitiveType.Cube);
        hips.transform.parent = spine.transform;
        hips.transform.localScale = new Vector3(hipWidth, 0.1f, 0.1f);
        hips.transform.position = spine.transform.position + Vector3.down * (height / 3);
    }
}