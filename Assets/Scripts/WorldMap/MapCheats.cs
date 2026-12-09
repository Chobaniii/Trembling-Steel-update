using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Cheat codes typed on the map with the arrow keys, 1 2 3, B, A and Enter. Each marks a
/// territory's levels beaten (its boss's power with them), then the map reloads to show it:
///   Ice:    ↑ ↑ ↑ ↑ 1 2 3        Lava:   ↓ ↓ ↓ 1 2 3
///   Forest: ← ← ← 1 2 3          Air:    → → → 1 2 3
///   Everything, and the final boss: ↑ ↑ ↓ ↓ ← → ← → B A Enter (every level beaten, the
///   Reckoning not, so the keep calls him to it).
/// </summary>
public class MapCheats : MonoBehaviour
{
    [SerializeField] WorldMapData worldData;

    const Key Up = Key.UpArrow, Down = Key.DownArrow, Left = Key.LeftArrow, Right = Key.RightArrow;

    // Each code and the levels it opens: the scenes starting with this (all of them for "").
    static readonly (Key[] code, string scenes)[] Codes =
    {
        (new[] { Up, Up, Up, Up, Key.Digit1, Key.Digit2, Key.Digit3 }, "Ice"),
        (new[] { Down, Down, Down, Key.Digit1, Key.Digit2, Key.Digit3 }, "Lava"),
        (new[] { Left, Left, Left, Key.Digit1, Key.Digit2, Key.Digit3 }, "Forest"),
        (new[] { Right, Right, Right, Key.Digit1, Key.Digit2, Key.Digit3 }, "Air"),
        (new[] { Up, Up, Down, Down, Left, Right, Left, Right, Key.B, Key.A, Key.Enter }, ""),
    };

    static readonly Key[] Watched = Codes.SelectMany(c => c.code).Distinct().ToArray();
    readonly List<Key> typed = new List<Key>();

    void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || SceneLoader.Instance.IsLoading)
            return;
        foreach (Key key in Watched)
        {
            if (keyboard[key].wasPressedThisFrame)
                typed.Add(key);
        }
        if (typed.Count > 20)
            typed.RemoveAt(0);
        foreach ((Key[] code, string scenes) in Codes)
        {
            if (typed.Count >= code.Length && typed.Skip(typed.Count - code.Length).SequenceEqual(code))
            {
                typed.Clear();
                Open(scenes);
                return;
            }
        }
    }

    void Open(string scenes)
    {
        foreach (WorldInfo world in worldData.worlds.Where(w => w.sceneName.StartsWith(scenes)))
            GameProgress.MarkCleared(world.sceneName);
        if (scenes == "")
            GameProgress.MarkUncleared(SceneNames.Reckoning); // the final boss open again, even if he's beaten it
        Sfx.Play(Sfx.Bank.finaleReveal, 0.8f, 0.02f);
        SceneLoader.Load(SceneNames.WorldMap);
    }
}
