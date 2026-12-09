using UnityEngine;

/// <summary>
/// Every sound effect, by the game event that plays it (Assets/Audio/SFX; see the event
/// guides there). The builder fills Assets/Resources/SoundBank.asset; Sfx plays from it.
/// Where an event has several clips one is picked at random, never the same twice running.
/// The enemies' attack sounds are by type instead (Enemy's Attack Sound): 0 armored/blade/
/// slash, 1 wraith/club/blunt, 2 heavy/claw, 3 blade/axe/crush.
/// </summary>
[CreateAssetMenu(fileName = "SoundBank", menuName = "Game/Sound Bank")]
public class SoundBank : ScriptableObject
{
    [Header("His steps, by ground (see PlayerController.Surface)")]
    public AudioClip[] stepStone, stepGrass, stepIce, stepCastle, stepLava, stepCloud;

    [Header("Moving")]
    public AudioClip[] jump, jumpShort, land, landHeavy, landIce, bounce, windLaunch, gustLaunch, iceSlide;

    [Header("His sword")]
    public AudioClip[] swing, heavySwing, heavyDouble, draw, switchBlade, swordRun, swordAir;

    [Header("How he's doing")]
    public AudioClip[] hurt, death, respawn, checkpoint, goal, powerEmpty;

    [Header("Hitting things")]
    public AudioClip[] armorHit, wraithHit, doorHit, boulderSmash;

    [Header("Enemies")]
    public AudioClip[] armorStagger, wraithStagger, armorDeath, wraithDeath, attackPrep, attackSwing, attackImpact;

    [Header("Bosses")]
    public AudioClip[] bossHit, bossStagger, bossDefeat;

    [Header("Hazards")]
    public AudioClip[] icicleTremble, icicleFall, iceShatter, updraft, gustBurst, slabFall, cloudPuff, crustCrack, crustCollapse,
                       lavaWarning, lavaRise, lavaSink, geyserWarning, geyserEruption;

    [Header("Menus")]
    public AudioClip[] menuHover, menuSelect, menuConfirm, menuBack, menuDisabled, menuError, sceneChange,
                       optionsOpen, optionsClose, slider, popupOpen, popupClose;

    [Header("The map")]
    public AudioClip[] mapStep, nodeHover, nodeInteract, levelLocked, levelEnter, nodeCleared, nodeUnlocked, finaleReveal;

    /// <summary>Where a scene is, for its sound (see Ambience): the index into Places.</summary>
    public enum Where { Battlefield, Forest, Ice, Sky, Lava, Castle, Map }

    [Header("Places, by Where (see Ambience)")]
    public Place[] places;

    /// <summary>A place's sound: its loops, under the music, and the sounds heard there now and then.</summary>
    [System.Serializable]
    public class Place
    {
        public string name;
        public AudioClip[] loops;
        public float volume = 0.7f;
        public Accent[] accents;
    }

    [System.Serializable]
    public class Accent
    {
        public AudioClip[] clips;
        public float volume = 0.5f;
        [Tooltip("Seconds between them, at random in this range.")] public Vector2 every = new Vector2(10f, 30f);
    }
}
