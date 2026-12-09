using System.Collections;
using System.Linq;
using UnityEngine;

/// <summary>
/// Back on the map with every level cleared (once): he can't move while the camera pulls
/// back to show the whole island, closes in on each territory's castle in turn, and last on
/// the keep in the middle, whose spot turns from blue to yellow: the keep calls him back
/// (see GameProgress.KeepCalls). Then the camera returns to him.
/// </summary>
public class FinaleIntro : MonoBehaviour
{
    [SerializeField] WorldMapData worldData;
    [SerializeField] Camera mapCamera;
    [SerializeField, Tooltip("The map camera's Pixel Perfect Camera, off while this moves the camera.")] Behaviour pixelPerfect;
    [SerializeField] CameraFollow follow;
    [SerializeField, Tooltip("Shown whole first, around the middle of the map.")] Vector2 islandSize;
    [SerializeField, Tooltip("Shown up close in turn: the territories' castles, then the keep.")] Vector2[] castles;
    [SerializeField, Tooltip("World 1's spot, at the keep.")] WorldNode keep;
    [SerializeField, Tooltip("How much of the map's height a castle shot shows, in units.")] float closeUp = 2.4f;
    [SerializeField] float moveTime = 1.2f, holdTime = 1.3f;

    IEnumerator Start()
    {
        if (GameProgress.FinaleSeen || !worldData.worlds.All(w => w.IsCleared))
            yield break;

        WorldMapManager.Instance.InCutscene = true;
        while (SceneLoader.Instance.IsLoading)
            yield return null;
        yield return null; // the Pixel Perfect Camera has set its size
        float normalSize = mapCamera.orthographicSize;
        pixelPerfect.enabled = false;
        follow.enabled = false;

        yield return Move(Vector2.zero, Mathf.Max(islandSize.y, islandSize.x / mapCamera.aspect) * 0.5f);
        yield return new WaitForSeconds(holdTime);
        foreach (Vector2 castle in castles)
        {
            yield return Move(castle, closeUp * 0.5f);
            yield return new WaitForSeconds(holdTime);
        }

        GameProgress.FinaleSeen = true;
        keep.ApplyWorld(WorldMapManager.Instance.GetWorld(keep.WorldIndex)); // blue to yellow
        Sfx.Play(Sfx.Bank.finaleReveal, 0.8f, 0.02f);
        yield return keep.Burst();
        yield return new WaitForSeconds(holdTime * 1.5f);

        yield return Move(GameObject.FindWithTag("Player").transform.position, normalSize);
        pixelPerfect.enabled = true;
        follow.enabled = true;
        follow.SnapToTarget();
        WorldMapManager.Instance.InCutscene = false;
    }

    IEnumerator Move(Vector2 to, float size)
    {
        Vector3 from = mapCamera.transform.position;
        float fromSize = mapCamera.orthographicSize;
        for (float t = 0f; t < moveTime; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / moveTime);
            mapCamera.transform.position = Vector3.Lerp(from, new Vector3(to.x, to.y, from.z), k);
            mapCamera.orthographicSize = Mathf.Lerp(fromSize, size, k);
            yield return null;
        }
        mapCamera.transform.position = new Vector3(to.x, to.y, from.z);
        mapCamera.orthographicSize = size;
    }
}
