using UnityEngine;

public class ParticleSpawner : MonoBehaviour
{
    public GameObject particlePrefab;
    public int count = 200;
    public Vector2 spawnMin = new Vector2(-3, 2);
    public Vector2 spawnMax = new Vector2(3, 3);

    void Start()
    {
        for (int i = 0; i < count; i++)
        {
            Vector2 pos = new Vector2(
                Random.Range(spawnMin.x, spawnMax.x),
                Random.Range(spawnMin.y, spawnMax.y)
            );

            GameObject go = Instantiate(particlePrefab, pos, Quaternion.identity);

            var pc = go.GetComponent<ParticleColor>();
            if (pc != null)
            {
                pc.SetColor((LaserColor)Random.Range(0, 3));
            }

        }
    }
}
