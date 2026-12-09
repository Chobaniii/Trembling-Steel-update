using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Shape = System.Func<float, float, bool>; // a drawing shape: (x, y) => is this pixel inside?

/// <summary>
/// Generates the playable game: placeholder sprites, player sprite import settings,
/// layers, input actions, prefabs, the three scenes, and the Build Settings list.
///
/// Menu: Tools > Build Game Scenes
/// Batch: Unity -batchmode -projectPath . -executeMethod ProjectBuilder.BuildAll -quit -logFile -
///
/// Safe to run again. Scenes, prefabs and placeholder sprites are regenerated in place
/// (their GUIDs are kept, so references don't break). Two assets are only created if
/// missing, so your edits to them survive a rebuild:
///   Assets/Settings/GameControls.inputactions  (key bindings)
///   Assets/Data/WorldMapData.asset             (world names, colors, locked flags)
/// Anything you tweak by hand in the generated scenes or prefabs IS overwritten, so
/// change default values in the scripts (or stop rebuilding once you edit by hand).
/// </summary>
public static class ProjectBuilder
{
    // ------------------------------------------------------------------ settings

    // The game's name (also the built app's name) and the studio, shown as the company.
    const string GameTitle = "Trembling Steel";
    const string StudioName = "One More Pixel";

    const string PlayerArtFolder = "Assets/Art/Player";
    // One folder of frames per animation, played in file-name order, all drawn on the
    // same canvas at the same scale.
    const string PlayerIdleFolder = PlayerArtFolder + "/Idle";
    const string PlayerRunFolder = PlayerArtFolder + "/Run";
    const string PlayerJumpFolder = PlayerArtFolder + "/Jump";
    const string PlayerAttackFolder = PlayerArtFolder + "/Attack";
    const string PlayerRunningAttackFolder = PlayerArtFolder + "/RunningAttack";
    const string PlayerJumpingAttackFolder = PlayerArtFolder + "/JumpingAttack";
    // How tall the knight is drawn, in units before the prefabs scale him: the size the
    // game was tuned with. The frames' pixels per unit follow from it, so art drawn at any
    // resolution comes out the same size.
    const float PlayerArtHeight = 1.51f;
    // The attack animations are drawn bigger than the idle and run: 1.36x, measured from his
    // face and boots. Their pixels per unit are scaled to match, so he's one size in all of them.
    const float PlayerAttackDrawnScale = 1.36f;
    const float PlayerJumpDrawnScale = 1.55f; // the jump frames, likewise

    // The chibi he becomes on the world map, and how tall it stands there in units (about
    // the size of the old map icon).
    const string ChibiWalkFolder = "Assets/Art/Chibi/Walk";
    const float ChibiMapHeight = 0.6f;

    // The enemies, drawn on 320x180 canvases like the knight's frames: standing still, and
    // a folder of attack frames each. Their heights in units (the knight is 0.83 tall).
    // The enemies' drawings, attacks and walks (the wraith's walk is its float), on 1600x900 canvases.
    const string ArmorArtPath = "Assets/Art/Enemies/HeadlessKnight/HeadlessKnight.png";
    const string ArmorAttackFolder = "Assets/Art/Enemies/HeadlessKnight/Swing";
    const string ArmorWalkFolder = "Assets/Art/Enemies/HeadlessKnight/Walk";
    const string WraithArtPath = "Assets/Art/Enemies/UpdatedWraith/Wraith.png";
    const string WraithDashArt = "Assets/Art/Enemies/UpdatedWraith/Dash";
    const string WraithAttackFolder = PlaceholderArtFolder + "/Foes/WraithDash"; // its dash, drawn bigger than its float, scaled to match (see FrameScales)
    const string WraithWalkFolder = "Assets/Art/Enemies/UpdatedWraith/Float";
    const string SkeletonFolder = "Assets/Art/Enemies/SkeletonArcher";
    const string BossArtFolder = "Assets/Art/Enemies/Bosses";
    const string DeathPoofFolder = "Assets/Art/Effects/DeathPoof";
    const string MusicFolder = "Assets/Audio/Music";
    const float SkeletonHeight = 0.95f;
    const float ArmorHeight = 1.0f;
    const float WraithHeight = 1.1f;

    const int PixelsPerUnit = 100;

    // Pixel Perfect Camera reference resolution. 960x540 scales by exactly 2 to 1080p
    // and 4 to 4K. Larger numbers show more of the level (and a smaller player).
    const int ReferenceWidth = 960;
    const int ReferenceHeight = 540;

    // When measuring the player sprite, a pixel column counts as "body" if it's at least
    // this fraction as tall as the tallest column. This leaves out the thin sword blade.
    const float BodyColumnThreshold = 0.25f;

    const string GroundLayer = "Ground";
    const string PlayerLayer = "Player";

    const string ScenesFolder = "Assets/Scenes";
    const string PrefabsFolder = "Assets/Prefabs";
    const string PlaceholderArtFolder = "Assets/Art/Placeholder";
    const string DataFolder = "Assets/Data";
    const string SettingsFolder = "Assets/Settings";
    const string ControlsPath = SettingsFolder + "/GameControls.inputactions";
    const string NoFrictionPath = SettingsFolder + "/PlayerNoFriction.physicsMaterial2D";
    const string WorldDataPath = DataFolder + "/WorldMapData.asset";

    // Sprites and prefabs made along the way, passed to the scene builders.
    class Art
    {
        public Sprite playerIdle; // the first idle frame
        public Sprite[] playerIdleFrames, playerRunFrames, playerJumpFrames, playerAttackFrames, playerRunningAttackFrames, playerJumpingAttackFrames;
        public Sprite[] chibiWalkFrames;
        public Sprite[] sweepCovers, sweepGusts; // the levels' opening sweeps, by territory
        public Sprite[] arenaWalls, arenaFloors;  // the boss arenas' castle halls, by territory
        public Sprite[] castleFronts;             // and the castles seen from outside, doors shut
        public Sprite mushroom, icicle, vent, windStreak, lavaPool, lavaBody, caveWall; // the stages' (see DrawStageArt)
        public Sprite[] hurler;                   // the Stone Hurler: standing, then its throw (see DrawHurler)
        public Sprite[] crumblingLedges;          // by territory
        public Sprite slash, slashGlow, slashCore;  // the boss finisher's (see DrawSlash)
        public Sprite[] flames, iceShards, bolts, leaves; // its elements' bits (see DrawFinisherBits), also the powers'
        public Sprite boulder, shieldRing;                // the stone power's
        public Sprite icePeaks, lavaSea, lavaArenaSky, skyArenaSky, smokePuff, smokeHaze, lavaGlow, sun, lightRays;
        public Sprite armor, wraith;
        public Sprite[] armorWalkFrames, wraithWalkFrames;
        public Sprite skeleton, arrow;
        public Sprite[] skeletonShootFrames, skeletonWalkFrames;
        public Sprite[] bosses;                    // by territory (MapWorlds order; the ash has none), then the Shadow Man
        public Dictionary<string, Sprite[]>[] bossFrames; // the animated bosses' (see BossAnimations), by folder
        public Sprite[] blackLightning, giantFireball;    // the final boss's
        public Sprite[] deathPoof;
        public Sprite[] armorAttackFrames, wraithAttackFrames;
        public PlayerAnimation.Skin[] bladeSkins;  // his frames with each power's blade out (see Reskin)
        public Sprite[] swords;                    // each power's sword, coming out as its blade is drawn
        public Sprite[] powerBits;                 // and its bits off each swing: a flame, a snowflake, a gust, a rock
        public Sprite[][] foeArmors, foeWraiths;  // each territory's (see TerritoryFoes): the drawing, then the attack frames
        public Sprite greatShadow;                // the Reckoning's great black shadow
        public Vector2 playerBodySize; // collider size in units
        public Sprite spikes, flagPole, flag, goal;
        public Sprite levelGround, levelHillBig, levelHillSmall, bush, mountains;
        public Sprite ashSky, ruinedCastle, rubble, smokePlume;
        public Sprite sword, spear, arrows, shield, tornBanner, wheel;
        public Sprite deadCampfire, campfireSmoke, crow, helmet, palisade;
        public Sprite castleFloor, gateRuin, castleWall, pillar, pillarStump, fallenColumn, tapestry;
        public Sprite nodeBody, nodeRing, nodeGlow, shadow;
    }

    class Prefabs
    {
        public GameObject sceneLoader, player, platform, spikes, checkpoint, goal;
        public GameObject mapPlayer, worldNode;
        public GameObject armor, wraith, hurler, skeleton;
        public GameObject[] bosses;               // by territory, then the Shadow Man (see BossSprites)
        public Sprite[] deathPoof;                // his death's puff, and World 0's slash (see LevelManager)
        public Sprite slash, slashEdge;
    }

    // --------------------------------------------------------------- entry point

    [MenuItem("Tools/Build Game Scenes")]
    public static void BuildAll()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("Exit Play Mode before running Tools > Build Game Scenes.");
            return;
        }

        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        // Work in an empty scene so temporary objects never end up in one of yours.
        NewScene();

        CreateFolders();
        EnsureLayer(GroundLayer);
        EnsureLayer(PlayerLayer);
        UseTopDownSorting();

        var art = new Art();
        ImportPlayerArt(art);
        DrawPlaceholderArt(art);
        CreateControls();
        PhysicsMaterial2D noFriction = CreateNoFrictionMaterial();
        CreateWorldData();
        StreamMusic();
        CreateSoundBank();
        ui = CreateMenuArt(); // before the prefabs: the map labels use the pixel font

        Prefabs prefabs = CreatePrefabs(art, noFriction);

        BuildMainMenu(prefabs, art);
        BuildLevel00(prefabs, art);
        // World 1, then each territory's two stages and its boss arena.
        foreach (var level in MapLevels())
        {
            if (level.territory == 0)
                BuildLevel01(prefabs, art, level.scene, level.name);
            else if (level.level == 2)
                BuildBossArena(prefabs, art, level.scene, level.name, level.territory);
            else
                BuildStage(prefabs, art, level.scene, level.name, level.territory, level.level);
        }
        BuildReckoning(prefabs, art);
        BuildCredits(prefabs);
        BuildWorldMap(prefabs, art);

        UpdateBuildSettings();
        PlayerSettings.productName = GameTitle;
        PlayerSettings.companyName = StudioName;
        AssetDatabase.SaveAssets();

        if (!Application.isBatchMode)
        {
            UseEvenGameViewSize();
            EditorSceneManager.OpenScene(ScenePath(SceneNames.MainMenu));
        }

        Debug.Log("ProjectBuilder: finished. Scenes: " + string.Join(", ", EditorBuildSettings.scenes.Select(s => s.path)));
    }

    // Builds the game as a Mac app you can double-click, into Builds/ (not committed).
    // Run Tools > Build Game Scenes first if the scenes are out of date.
    [MenuItem("Tools/Build Game App")]
    public static void BuildMacApp()
    {
        string path = $"Builds/{GameTitle}.app";
        if (BuildApp(path, BuildTarget.StandaloneOSX) && !Application.isBatchMode)
            EditorUtility.RevealInFinder(path);
    }

    // Builds the game for Windows into Builds/Trembling Steel (Windows)/ and zips that
    // folder, ready to send: unzip it anywhere and run the .exe inside (it needs the files
    // next to it). Needs Unity's Windows Build Support
    // (Mono) module. Run Tools > Build Game Scenes first if the scenes are out of date.
    [MenuItem("Tools/Build Windows App")]
    public static void BuildWindowsApp()
    {
        string folder = $"Builds/{GameTitle} (Windows)";
        if (Directory.Exists(folder))
            Directory.Delete(folder, true); // nothing left over from an older build
        if (!BuildApp($"{folder}/{GameTitle}.exe", BuildTarget.StandaloneWindows64))
            return;

        foreach (string debugInfo in Directory.GetDirectories(folder, "*_DoNotShip"))
            Directory.Delete(debugInfo, true); // Burst's debug symbols, not for players

        string zip = folder + ".zip";
        File.Delete(zip);
        System.IO.Compression.ZipFile.CreateFromDirectory(folder, zip, System.IO.Compression.CompressionLevel.Optimal, includeBaseDirectory: true);
        Debug.Log($"ProjectBuilder: zipped the Windows build: {Path.GetFullPath(zip)}");
        if (!Application.isBatchMode)
            EditorUtility.RevealInFinder(zip);
    }

    // Builds the scenes in Build Settings for a platform. In batch mode a failed build
    // ends Unity with an error, so scripts can tell.
    static bool BuildApp(string path, BuildTarget target)
    {
        var report = BuildPipeline.BuildPlayer(EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            path, target, BuildOptions.None);
        bool succeeded = report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded;
        Debug.Log($"ProjectBuilder: {target} build {report.summary.result}: {Path.GetFullPath(path)}");
        if (!succeeded && Application.isBatchMode)
            EditorApplication.Exit(1);
        return succeeded;
    }

    // Pins the Game view to 1920x1080, the size the game is laid out for, so the editor
    // shows what the game shows. On other sizes (Free Aspect) the Pixel Perfect Camera
    // shows more of the title screen and map than intended, and on odd sizes it prints a
    // red "Rendering at an odd-numbered resolution" warning over the view.
    // Also turns on the Game view's VSync: without it scrolling stutters in the editor.
    static void UseEvenGameViewSize(bool quiet = false)
    {
        try
        {
            PlayModeWindow.GetRenderingResolution(out uint width, out uint height);
            if (width == 0 || height == 0)
                return; // no Game view open

            if (width != 1920 || height != 1080)
            {
                PlayModeWindow.SetCustomRenderingResolution(1920, 1080, "1920x1080");
                Debug.Log($"ProjectBuilder: set the Game view to 1920x1080 (it was {width}x{height}), the size the game is laid out for.");
            }

            System.Type gameViewType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            foreach (Object gameView in Resources.FindObjectsOfTypeAll(gameViewType))
                gameViewType.GetProperty("vSyncEnabled")?.SetValue(gameView, true);
        }
        catch (System.Exception exception)
        {
            if (!quiet)
            {
                Debug.LogWarning("ProjectBuilder: couldn't set up the Game view. Pick 1920x1080 in its resolution menu " +
                                 "to see the game as it's laid out. (" + exception.Message + ")");
            }
        }
    }

    // Also check whenever the editor loads the project's scripts, so the warning stays
    // away without anyone having to run the builder.
    [InitializeOnLoadMethod]
    static void CheckGameViewSizeOnLoad()
    {
        if (!Application.isBatchMode)
            EditorApplication.delayCall += () => UseEvenGameViewSize(quiet: true);
    }

    // ------------------------------------------------------------ project setup

    static void CreateFolders()
    {
        foreach (string folder in new[] { ScenesFolder, PrefabsFolder, PlaceholderArtFolder, PlayerArtFolder, DataFolder, SettingsFolder })
            EnsureFolder(folder);
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;

        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    // Adds a named layer in the first free user slot (8-31), unless it already exists.
    static void EnsureLayer(string layerName)
    {
        var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        SerializedProperty layers = tagManager.FindProperty("layers");

        for (int i = 0; i < layers.arraySize; i++)
        {
            if (layers.GetArrayElementAtIndex(i).stringValue == layerName)
                return;
        }

        for (int i = 8; i < layers.arraySize; i++)
        {
            SerializedProperty slot = layers.GetArrayElementAtIndex(i);
            if (string.IsNullOrEmpty(slot.stringValue))
            {
                slot.stringValue = layerName;
                tagManager.ApplyModifiedPropertiesWithoutUndo();
                return;
            }
        }

        throw new System.Exception($"No free layer slot for '{layerName}'.");
    }

    // The world map is top-down: things lower on screen should draw in front. This
    // tells the 2D renderer to sort sprites with the same sorting order by their Y
    // position. The side-scrolling level gives everything explicit orders, so it's
    // unaffected.
    static void UseTopDownSorting()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Renderer2DData"))
        {
            var rendererData = new SerializedObject(AssetDatabase.LoadAssetAtPath<Object>(AssetDatabase.GUIDToAssetPath(guid)));
            SerializedProperty mode = rendererData.FindProperty("m_TransparencySortMode");
            SerializedProperty axis = rendererData.FindProperty("m_TransparencySortAxis");
            if (mode == null || axis == null)
            {
                Debug.LogWarning("ProjectBuilder: couldn't set the 2D renderer's sort axis; world map depth sorting may be off.");
                continue;
            }

            mode.intValue = (int)TransparencySortMode.CustomAxis;
            axis.vector3Value = Vector3.up;
            rendererData.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    // ------------------------------------------------------------------- sprites

    // Measures the knight in the first idle frame (his height sets the pixels per unit,
    // his body the collider), then imports every animation's frames the same way. Nothing
    // is cropped: frames keep the artist's placement on the canvas, so they line up.
    static void ImportPlayerArt(Art art)
    {
        string[] idle = PlayerFrames(PlayerIdleFolder);
        Color32[] pixels = ReadPixels(idle[0], out int width, out int height); // row 0 is the bottom of the image

        // Count visible pixels in each column, and find the lowest and highest visible rows.
        var columnCounts = new int[width];
        int bottom = height;
        int top = -1;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (pixels[y * width + x].a == 0)
                    continue;

                columnCounts[x]++;
                bottom = Mathf.Min(bottom, y);
                top = Mathf.Max(top, y);
            }
        }

        if (top < 0)
            throw new System.Exception($"{idle[0]} is completely transparent.");

        // The body is the span of tall columns. The sword blade is only a few pixels tall per column.
        float minBodyColumn = columnCounts.Max() * BodyColumnThreshold;
        int bodyLeft = System.Array.FindIndex(columnCounts, count => count >= minBodyColumn);
        int bodyRight = System.Array.FindLastIndex(columnCounts, count => count >= minBodyColumn);

        float pixelsPerUnit = (top - bottom + 1) / PlayerArtHeight;
        art.playerBodySize = new Vector2(bodyRight - bodyLeft + 1, top - bottom + 1) / pixelsPerUnit;

        // His animations in PlayerAnimation's order, how big each is drawn, and each made again
        // plain (his slash trail white) and with each power's blade out (see Reskin), every
        // version on his own frames' pivot.
        (string folder, float pixelsPerUnit)[] animations =
        {
            (PlayerIdleFolder, pixelsPerUnit), (PlayerRunFolder, pixelsPerUnit), (PlayerJumpFolder, pixelsPerUnit * PlayerJumpDrawnScale),
            (PlayerAttackFolder, pixelsPerUnit * PlayerAttackDrawnScale), (PlayerRunningAttackFolder, pixelsPerUnit * PlayerAttackDrawnScale),
            (PlayerJumpingAttackFolder, pixelsPerUnit * PlayerAttackDrawnScale),
        };
        PlayerAnimation.Skin Skin(int blade)
        {
            Sprite[][] frames = animations.Select(animation =>
            {
                string[] own = PlayerFrames(animation.folder);
                return ImportAnimation(ReskinFrames(own, blade), animation.pixelsPerUnit, own);
            }).ToArray();
            return new PlayerAnimation.Skin { idle = frames[0], run = frames[1], jump = frames[2], attack = frames[3], runningAttack = frames[4], jumpingAttack = frames[5] };
        }
        PlayerAnimation.Skin plain = Skin(-1);
        (art.playerIdleFrames, art.playerRunFrames, art.playerJumpFrames, art.playerAttackFrames, art.playerRunningAttackFrames, art.playerJumpingAttackFrames) =
            (plain.idle, plain.run, plain.jump, plain.attack, plain.runningAttack, plain.jumpingAttack);
        art.bladeSkins = Enumerable.Range(0, BladeSkins.Length).Select(Skin).ToArray();
        art.playerIdle = art.playerIdleFrames[0];

        // Each power's sword, drawn on the knight's canvas (so at his size), its pivot in the middle of the drawing.
        art.swords = BladeSkins.Take(Powers).Select(name =>
        {
            string path = $"{PlayerArtFolder}/Swords/{name}.png";
            Color32[] sword = ReadPixels(path, out int swordWidth, out int swordHeight);
            int[] drawn = Enumerable.Range(0, sword.Length).Where(i => sword[i].a > 0).ToArray();
            var middle = new Vector2((drawn.Min(i => i % swordWidth) + drawn.Max(i => i % swordWidth) + 1) * 0.5f / swordWidth,
                                     (drawn.Min(i => i / swordWidth) + drawn.Max(i => i / swordWidth) + 1) * 0.5f / swordHeight);
            ConfigureSprite(path, pixelsPerUnit, middle, SpriteMeshType.Tight, Vector4.zero);
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }).ToArray();

        // Each power's bit (Assets/Art/Player/Effects/), cut out of its big canvas and sized
        // this many units across: a flame, a snowflake, a gust (wider), a rock.
        float[] bitSizes = { 0.3f, 0.28f, 0.5f, 0.3f };
        art.powerBits = BladeSkins.Take(Powers).Select((name, power) =>
        {
            Color32[] canvas = ReadPixels($"{PlayerArtFolder}/Effects/{name}.png", out int canvasWidth, out _);
            int[] drawn = Enumerable.Range(0, canvas.Length).Where(i => canvas[i].a > 0).ToArray();
            int left = drawn.Min(i => i % canvasWidth), bottom = drawn.Min(i => i / canvasWidth);
            int width = drawn.Max(i => i % canvasWidth) - left + 1, height = drawn.Max(i => i / canvasWidth) - bottom + 1;
            var bit = new Texture2D(width, height, TextureFormat.RGBA32, false);
            bit.SetPixels32(Enumerable.Range(0, width * height).Select(i => canvas[(bottom + i / width) * canvasWidth + left + i % width]).ToArray());
            string path = $"{PlaceholderArtFolder}/{name}Bit.png";
            File.WriteAllBytes(path, bit.EncodeToPNG());
            Object.DestroyImmediate(bit);
            AssetDatabase.ImportAsset(path);
            ConfigureSprite(path, Mathf.Max(width, height) / bitSizes[power], new Vector2(0.5f, 0.5f), SpriteMeshType.Tight, Vector4.zero);
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }).ToArray();

        // The world map's chibi, and the enemies.
        art.chibiWalkFrames = ImportByHeight(PlayerFrames(ChibiWalkFolder), ChibiMapHeight);
        // Each enemy's drawing and attack frames are imported together, so they share a pivot.
        // (Its drawing, then its attack, then its walk: see SplitEnemy.)
        // (Drawn 5x and shrunk a lot on screen: smoothed, or their pixels would pop as they move.)
        Sprite[] armor = ImportByHeight(EnemyFrames(ArmorArtPath, ArmorAttackFolder, ArmorWalkFolder), ArmorHeight, smooth: true);
        Rescale(WraithDashArt, WraithAttackFolder, FrameScales["UpdatedWraith/Dash"]);
        Sprite[] wraith = ImportByHeight(EnemyFrames(WraithArtPath, WraithAttackFolder, WraithWalkFolder), WraithHeight, smooth: true);
        (art.armor, art.armorAttackFrames, art.armorWalkFrames) = SplitEnemy(armor, ArmorAttackFolder);
        (art.wraith, art.wraithAttackFrames, art.wraithWalkFrames) = SplitEnemy(wraith, WraithAttackFolder);
        string skeletonAttack = SkeletonFolder + "/Shoot";
        Sprite[] skeleton = ImportByHeight(EnemyFrames(SkeletonFolder + "/SkeletonArcher.png", skeletonAttack, SkeletonFolder + "/Walk"), SkeletonHeight, smooth: true);
        (art.skeleton, art.skeletonShootFrames, art.skeletonWalkFrames) = SplitEnemy(skeleton, skeletonAttack);
        // Its arrow, at the skeleton's own scale (the same canvas), pointing right from its middle.
        art.arrow = ImportCentered(SkeletonFolder + "/Arrow.png", VisibleHeight(SkeletonFolder + "/SkeletonArcher.png") / SkeletonHeight);
        // The death poof, about a unit across, around its middle.
        art.deathPoof = PlayerFrames(DeathPoofFolder).Select(frame => ImportCentered(frame, 820f / 1.1f, new Vector2(0.5f, 0.5f))).ToArray();
        art.bossFrames = BossSprites.Select((_, i) => BossAnimations.ContainsKey(i) ? ImportBossAnimation(i) : null).ToArray();
        art.bosses = BossSprites.Select((boss, i) => BossAnimations.TryGetValue(i, out var animation) ? art.bossFrames[i][animation.walk][0]
                                                                                                        : ImportBoss(boss.file, boss.height, boss.mirror)).ToArray();
        // The final boss's black lightning, 4.2 units tall from where it strikes (sized by its full
        // bolt, the 4th frame), and the giant fireball, 1.4 across around its middle.
        string[] bolt = PlayerFrames("Assets/Art/Effects/BlackLightning");
        art.blackLightning = ImportAnimation(bolt, VisibleHeight(bolt[3]) / 4.2f);
        string[] fireball = PlayerFrames("Assets/Art/Effects/GiantFireball");
        Sprite firstFlame = ImportCentered(fireball[0], 485f / 1.4f);
        art.giantFireball = fireball.Select(frame => ImportCentered(frame, 485f / 1.4f, firstFlame.pivot / firstFlame.rect.size)).ToArray();
        art.foeArmors = new Sprite[Territories.Length][];
        art.foeWraiths = new Sprite[Territories.Length][];
        for (int territory = 1; territory < Territories.Length; territory++)
        {
            var foes = TerritoryFoes[territory];
            art.foeArmors[territory] = Recolor(EnemyFrames(ArmorArtPath, ArmorAttackFolder, ArmorWalkFolder), foes.armor, foes.armorRamp, ArmorHeight);
            art.foeWraiths[territory] = Recolor(EnemyFrames(WraithArtPath, WraithAttackFolder, WraithWalkFolder), foes.wraith, foes.wraithRamp, WraithHeight);
        }
        art.greatShadow = art.bosses[^1]; // the Reckoning's shadow is the Shadow Man
        Debug.Log($"ProjectBuilder: player canvas {width}x{height}px, body columns {bodyLeft}-{bodyRight}, feet at row {bottom}, " +
                  $"head at row {top}, {pixelsPerUnit:F1} pixels per unit, collider {art.playerBodySize} units");
    }

    // Copies of an enemy's frames in a territory's colors, imported like the originals: each
    // pixel's brightness, from the drawing's darkest to its lightest, picks a color along the
    // ramp (dark, middle, light).
    static Sprite[] Recolor(string[] frames, string name, Color32[] ramp, float height)
    {
        string folder = $"{PlaceholderArtFolder}/Foes/{name}";
        Directory.CreateDirectory(folder);
        static float Brightness(Color32 c) => (c.r * 0.3f + c.g * 0.59f + c.b * 0.11f) / 255f;
        float[] lit = ReadPixels(frames[0], out _, out _).Where(c => c.a > 0).Select(Brightness).OrderBy(b => b).ToArray();
        float dark = lit[lit.Length / 50], light = lit[lit.Length - 1 - lit.Length / 50]; // past the odd stray pixel

        var paths = new string[frames.Length];
        for (int f = 0; f < frames.Length; f++)
        {
            Color32[] pixels = ReadPixels(frames[f], out int width, out int rows);
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a == 0)
                    continue;
                float t = Mathf.Clamp01((Brightness(pixels[i]) - dark) / (light - dark)) * 2f;
                Color32 color = t < 1f ? Color32.Lerp(ramp[0], ramp[1], t) : Color32.Lerp(ramp[1], ramp[2], t - 1f);
                color.a = pixels[i].a;
                pixels[i] = color;
            }
            var texture = new Texture2D(width, rows, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            paths[f] = $"{folder}/{name.Replace(" ", "")}_{f:00}.png";
            File.WriteAllBytes(paths[f], texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(paths[f]);
        }
        return ImportByHeight(paths, height, smooth: true);
    }

    // ---------------------------------------------------------- elemental blades
    //
    // His frames with each power's blade out (see PlayerAnimation.UseSkin), made from his own
    // at build time: the blade in the power's color (dark, middle, light) and his slash trail
    // (the pink) as its element (edge to core): fire flickering, ice, the wind's pale green
    // see-through streaks, the stone's gritty black. The golden blade keeps his purple trail.
    // With no blade out his trail is white. (Each swing also throws off its power's bits, see
    // PlayerPowers.)
    static readonly string[] BladeSkins = { "Fire", "Ice", "Wind", "Stone", "Golden" }; // PlayerPowers.Power order (the storm's is the wind), then the golden blade's
    const int Powers = 4; // the skins with their own sword and bits; the golden blade's comes after
    static readonly Color32[][] SkinBlades =
    {
        new[] { Rgb(110, 22, 16), Rgb(214, 54, 30), Rgb(255, 172, 84) },
        new[] { Rgb(22, 70, 140), Rgb(62, 160, 232), Rgb(214, 246, 255) },
        new[] { Rgb(40, 110, 10), Rgb(110, 210, 30), Rgb(200, 255, 140) },
        new[] { Rgb(70, 72, 76), Rgb(130, 132, 136), Rgb(196, 198, 202) },
        new[] { Rgb(120, 78, 8), Rgb(222, 170, 36), Rgb(255, 238, 150) },
    };
    static readonly Color32[][] SkinTrails =
    {
        new[] { Rgb(150, 24, 12), Rgb(232, 84, 24), Rgb(255, 170, 40), Rgb(255, 236, 140) },
        new[] { Rgb(30, 96, 180), Rgb(90, 190, 240), Rgb(190, 238, 255), Rgb(250, 255, 255) },
        new[] { Rgb(140, 190, 120), Rgb(190, 232, 170), Rgb(228, 250, 220), Rgb(255, 255, 255) },
        new[] { Rgb(6, 6, 8), Rgb(24, 22, 22), Rgb(46, 42, 40), Rgb(70, 64, 60) },
        null, // the golden blade: his own purple trail
    };
    static readonly Color32[] PlainTrail = { Rgb(176, 180, 190), Rgb(214, 218, 226), Rgb(240, 242, 246), Rgb(255, 255, 255) };

    static Color32 Ramp(Color32[] stops, float t)
    {
        t = Mathf.Clamp01(t) * (stops.Length - 1);
        int k = Mathf.Min((int)t, stops.Length - 2);
        return Color32.Lerp(stops[k], stops[k + 1], t - k);
    }

    static float Luma(Color32 c) => (c.r * 0.3f + c.g * 0.59f + c.b * 0.11f) / 255f;

    static bool IsSteel(Color32 c)
    {
        float mean = (c.r + c.g + c.b) / 3f;
        return c.a > 0 && Mathf.Max(c.r, Mathf.Max(c.g, c.b)) - Mathf.Min(c.r, Mathf.Min(c.g, c.b)) <= 14 && mean >= 92f && mean <= 240f;
    }

    // His blade in a frame: the longest straight run of steel-grey pixels (gaps of up to 3
    // allowed, each pixel counting for the lines either side too, as a blade is 2-3 pixels
    // wide and speckled), then the steel within 2.2 pixels of it. His hand breaks the blade
    // off from his sleeves, which are grey too.
    static HashSet<int> BladePixels(Color32[] pixels, int width)
    {
        var steel = Enumerable.Range(0, pixels.Length).Where(i => IsSteel(pixels[i])).ToList();
        float bestLength = -1f, bestFrom = 0f, bestTo = 0f;
        int bestDegrees = 0, bestRho = 0;
        var lines = new Dictionary<int, List<float>>();
        for (int degrees = 0; degrees < 180; degrees += 2)
        {
            float cos = Mathf.Cos(degrees * Mathf.Deg2Rad), sin = Mathf.Sin(degrees * Mathf.Deg2Rad);
            lines.Clear();
            foreach (int i in steel)
            {
                int x = i % width, y = i / width, rho = Mathf.RoundToInt(x * cos + y * sin);
                for (int near = rho - 1; near <= rho + 1; near++)
                {
                    if (!lines.TryGetValue(near, out List<float> along))
                        lines[near] = along = new List<float>();
                    along.Add(-x * sin + y * cos);
                }
            }
            foreach (KeyValuePair<int, List<float>> line in lines)
            {
                List<float> along = line.Value;
                along.Sort();
                for (int start = 0, k = 1; k <= along.Count; k++)
                {
                    if (k < along.Count && along[k] - along[k - 1] <= 3f)
                        continue;
                    float length = along[k - 1] - along[start];
                    if (k - start >= length * 0.5f && length > bestLength)
                        (bestLength, bestDegrees, bestRho, bestFrom, bestTo) = (length, degrees, line.Key, along[start], along[k - 1]);
                    start = k;
                }
            }
        }

        var blade = new HashSet<int>();
        if (bestLength < 14f)
            return blade;
        float bestCos = Mathf.Cos(bestDegrees * Mathf.Deg2Rad), bestSin = Mathf.Sin(bestDegrees * Mathf.Deg2Rad);
        foreach (int i in steel)
        {
            int x = i % width, y = i / width;
            float along = -x * bestSin + y * bestCos;
            if (Mathf.Abs(x * bestCos + y * bestSin - bestRho) <= 2.2f && along >= bestFrom - 1f && along <= bestTo + 1f)
                blade.Add(i);
        }
        return blade;
    }

    // One frame with this power's blade out (BladeSkins index), or none (-1: his trail white).
    // The seed keeps its flicker the same every build.
    static Color32[] Reskin(Color32[] pixels, int width, int blade, int seed)
    {
        var random = new System.Random(seed);
        float Between(float min, float max) => min + (float)random.NextDouble() * (max - min);
        var result = (Color32[])pixels.Clone();

        if (blade >= 0)
        {
            HashSet<int> steel = BladePixels(pixels, width);
            if (steel.Count > 0)
            {
                float darkest = steel.Min(i => Luma(pixels[i])), lightest = steel.Max(i => Luma(pixels[i]));
                foreach (int i in steel)
                    result[i] = Ramp(SkinBlades[blade], (Luma(pixels[i]) - darkest) / Mathf.Max(lightest - darkest, 0.001f));
            }
        }

        var trail = new HashSet<int>(Enumerable.Range(0, pixels.Length).Where(i => pixels[i].a > 0 && IsSlashTrail(pixels[i])));
        Color32[] stops = blade < 0 ? PlainTrail : SkinTrails[blade];
        if (trail.Count == 0 || stops == null)
            return result;
        string element = blade < 0 ? "Plain" : BladeSkins[blade];
        float edge = trail.Min(i => Luma(pixels[i])), core = trail.Max(i => Luma(pixels[i]));
        foreach (int i in trail)
        {
            float t = (Luma(pixels[i]) - edge) / Mathf.Max(core - edge, 0.001f);
            if (element == "Fire")
                t += Between(-0.18f, 0.18f);                  // flickering
            else if (element == "Wind")
                t += i / width % 3 == 0 ? 0.25f : -0.1f;      // speed lines
            else if (element == "Stone")
                t += Between(-0.25f, 0.25f);                  // gritty
            Color32 color = Ramp(stops, t);
            color.a = element == "Wind" ? (byte)170 : pixels[i].a;
            result[i] = color;
        }

        return result;
    }

    // Writes his frames made again with this blade (see Reskin) to their own folder, and
    // returns their paths. A frame that comes out the same as last build isn't rewritten.
    static string[] ReskinFrames(string[] frames, int blade)
    {
        string folder = $"{PlaceholderArtFolder}/Knight/{(blade < 0 ? "Plain" : BladeSkins[blade])}/{Path.GetFileName(Path.GetDirectoryName(frames[0]))}";
        Directory.CreateDirectory(folder);
        var paths = new string[frames.Length];
        for (int f = 0; f < frames.Length; f++)
        {
            Color32[] pixels = ReadPixels(frames[f], out int width, out int height);
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.SetPixels32(Reskin(pixels, width, blade, f * 31 + blade));
            byte[] png = texture.EncodeToPNG();
            Object.DestroyImmediate(texture);
            paths[f] = $"{folder}/{Path.GetFileName(frames[f])}";
            if (!File.Exists(paths[f]) || !File.ReadAllBytes(paths[f]).SequenceEqual(png))
            {
                File.WriteAllBytes(paths[f], png);
                AssetDatabase.ImportAsset(paths[f]);
            }
        }
        return paths;
    }

    // An enemy's frames: its drawing, its attack's, then its walk's.
    static string[] EnemyFrames(string drawing, string attackFolder, string walkFolder) =>
        PlayerFrames(attackFolder).Prepend(drawing).Concat(PlayerFrames(walkFolder)).ToArray();

    // Those frames, imported, back apart: the drawing, the attack, the walk.
    static (Sprite drawing, Sprite[] attack, Sprite[] walk) SplitEnemy(Sprite[] frames, string attackFolder)
    {
        int attacks = PlayerFrames(attackFolder).Length;
        return (frames[0], frames.Skip(1).Take(attacks).ToArray(), frames.Skip(1 + attacks).ToArray());
    }

    // The bosses' drawings (by territory, MapWorlds order; then the final boss), how tall they
    // stand in units, and whether to turn it to face right like the other enemies.
    static readonly (string file, float height, bool mirror)[] BossSprites =
    {
        (null, 0f, false),
        ("EarthGolem.png", 2f, true), ("Yeti.png", 2.1f, false), ("WindboundHarpy.png", 1.9f, false), ("Phoenix.png", 1.7f, false),
        ("ShadowMan.png", 2.4f, true), // the golem's and Shadow Man's drawn facing left
    };
    static readonly bool[] BossFlies = { false, false, false, true, true, false }; // the harpy and the phoenix hover

    // A boss's drawing, cleaned (see CleanBossFrame) into its own copy, and sized.
    static Sprite ImportBoss(string file, float height, bool mirror)
    {
        if (file == null)
            return null;
        string path = $"{PlaceholderArtFolder}/Boss{Path.GetFileNameWithoutExtension(file)}.png";
        Color32[] pixels = ReadPixels($"{BossArtFolder}/{file}", out int width, out int rows);
        WritePng(path, CleanBossFrame(pixels, width, mirror, 0f), width, rows);
        return ImportByHeight(new[] { path }, height)[0];
    }

    // The bosses drawn in motion (by BossSprites index), in Assets/Art/Enemies/Bosses/<name>/:
    // their walk (the phoenix and harpy flap in place; the golem's is its one standing frame),
    // their attacks' frames (see BossMoves), the Shadow Man's death.
    static readonly Dictionary<int, (string name, string walk, string[] attacks, string death)> BossAnimations =
        new Dictionary<int, (string, string, string[], string)>
        {
            [1] = ("Golem", "Idle", new[] { "Smash", "BoulderThrow" }, null),
            [3] = ("Harpy", "Idle", new[] { "DashAttack", "Dash" }, null),
            [2] = ("Yeti", "Walk", new[] { "Slash", "ChestPound" }, null),
            [4] = ("Phoenix", "Idle", new[] { "FireballAhead", "FireballDown" }, null),
            [5] = ("ShadowMan", "Walk", new[] { "Dash", "Element", "Summon" }, "Death"),
        };

    // A boss's animations, cleaned into their own copies (turned to face right if drawn facing left;
    // the fireballs drawn in the phoenix's and the boulder in the golem's throw taken out, as the
    // game's own fly from them) and
    // imported together, sized by its walk's first frame; by folder.
    static Dictionary<string, Sprite[]> ImportBossAnimation(int boss)
    {
        (string name, string walk, string[] attacks, string death) = BossAnimations[boss];
        string[] folders = attacks.Prepend(walk).Concat(death != null ? new[] { death } : new string[0]).ToArray();
        var copies = new List<string>();
        var counts = new List<int>();
        foreach (string folder in folders)
        {
            string[] frames = PlayerFrames($"{BossArtFolder}/{name}/{folder}");
            Directory.CreateDirectory($"{PlaceholderArtFolder}/Bosses/{name}/{folder}");
            float scale = FrameScales.TryGetValue($"{name}/{folder}", out float s) ? s : 1f;
            Vector2Int feet = default;
            foreach (string frame in frames)
            {
                string path = $"{PlaceholderArtFolder}/Bosses/{name}/{folder}/{Path.GetFileName(frame)}";
                Color32[] pixels = ReadPixels(frame, out int width, out int rows);
                float dropBelow = folder.StartsWith("Fireball") ? 0.05f : folder == "BoulderThrow" ? 0.3f : 0f;
                Color32[] cleaned = CleanBossFrame(pixels, width, BossSprites[boss].mirror, dropBelow);
                if (frame == frames[0])
                    feet = Feet(cleaned, width);
                WritePng(path, Scaled(cleaned, width, rows, scale, feet), width, rows);
                copies.Add(path);
            }
            counts.Add(frames.Length);
        }
        Sprite[] all = ImportByHeight(copies.ToArray(), BossSprites[boss].height, smooth: true);
        var byFolder = new Dictionary<string, Sprite[]>();
        for (int i = 0, at = 0; i < folders.Length; at += counts[i], i++)
            byFolder[folders[i]] = all.Skip(at).Take(counts[i]).ToArray();
        return byFolder;
    }

    // Animations drawn at another size than the rest of their character's (the yeti's slash bigger
    // than its walk, the Shadow Man's summoning smaller than the rest of him, the wraith's dash
    // bigger than its float), by "<folder>/<animation>": scaled by this, about the first frame's
    // feet. Measured by fitting each one's first frame over the walk's; all at most 1, so nothing
    // grows off its canvas (the boss is sized by its walk anyway).
    static readonly Dictionary<string, float> FrameScales = new Dictionary<string, float>
    {
        ["Yeti/Walk"] = 0.88f, ["Yeti/ChestPound"] = 0.88f,
        ["Phoenix/FireballAhead"] = 0.94f, ["Phoenix/FireballDown"] = 0.88f,
        ["ShadowMan/Walk"] = 0.86f, ["ShadowMan/Dash"] = 0.86f, ["ShadowMan/Element"] = 0.86f, ["ShadowMan/Death"] = 0.86f,
        ["UpdatedWraith/Dash"] = 0.8f,
    };

    // The middle of the lowest row drawn: where a character stands.
    static Vector2Int Feet(Color32[] pixels, int width)
    {
        int[] drawn = Enumerable.Range(0, pixels.Length).Where(i => pixels[i].a > 0).ToArray();
        int lowest = drawn.Min(i => i / width); // (rows count up from the bottom)
        return new Vector2Int((drawn.Min(i => i % width) + drawn.Max(i => i % width)) / 2, lowest);
    }

    // A frame scaled about a point (nearest pixel: the art is 5x pixels, they stay square enough).
    static Color32[] Scaled(Color32[] pixels, int width, int rows, float scale, Vector2Int about)
    {
        if (scale == 1f)
            return pixels;
        var scaled = new Color32[pixels.Length];
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int fromX = Mathf.FloorToInt(about.x + (x + 0.5f - about.x) / scale), fromY = Mathf.FloorToInt(about.y + (y + 0.5f - about.y) / scale);
                if (fromX >= 0 && fromX < width && fromY >= 0 && fromY < rows)
                    scaled[y * width + x] = pixels[fromY * width + fromX];
            }
        }
        return scaled;
    }

    // Scaled copies of a folder's frames, about its first frame's feet.
    static void Rescale(string from, string to, float scale)
    {
        Directory.CreateDirectory(to);
        Vector2Int feet = default;
        foreach (string frame in PlayerFrames(from))
        {
            Color32[] pixels = ReadPixels(frame, out int width, out int rows);
            if (feet == default)
                feet = Feet(pixels, width);
            WritePng($"{to}/{Path.GetFileName(frame)}", Scaled(pixels, width, rows, scale, feet), width, rows);
        }
    }

    // Any half-see-through pixel made solid or clear (the harpy has a faint haze), turned to
    // face right if asked, and any piece smaller than `dropBelow` of the biggest dropped (a
    // fireball or boulder drawn flying off).
    static Color32[] CleanBossFrame(Color32[] pixels, int width, bool mirror, float dropBelow)
    {
        var cleaned = new Color32[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            Color32 pixel = pixels[mirror ? i / width * width + width - 1 - i % width : i];
            pixel.a = pixel.a >= 128 ? (byte)255 : (byte)0;
            cleaned[i] = pixel;
        }
        if (dropBelow <= 0f)
            return cleaned;

        var piece = new int[cleaned.Length]; // which piece each pixel is in (0: none)
        var sizes = new List<int> { 0 };
        for (int seed = 0; seed < cleaned.Length; seed++)
        {
            if (cleaned[seed].a == 0 || piece[seed] != 0)
                continue;
            var stack = new Stack<int>();
            stack.Push(seed);
            piece[seed] = sizes.Count;
            int size = 0;
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                size++;
                foreach (int next in new[] { i - 1, i + 1, i - width, i + width })
                {
                    if (next >= 0 && next < cleaned.Length && Mathf.Abs(next % width - i % width) <= 1 && cleaned[next].a > 0 && piece[next] == 0)
                    {
                        piece[next] = sizes.Count;
                        stack.Push(next);
                    }
                }
            }
            sizes.Add(size);
        }
        int biggest = sizes.Max();
        for (int i = 0; i < cleaned.Length; i++)
        {
            if (piece[i] != 0 && sizes[piece[i]] < biggest * dropBelow)
                cleaned[i] = new Color32(0, 0, 0, 0);
        }
        return cleaned;
    }

    // Writes an image, unless it's the same as last build's, and imports it.
    static void WritePng(string path, Color32[] pixels, int width, int rows)
    {
        var texture = new Texture2D(width, rows, TextureFormat.RGBA32, false);
        texture.SetPixels32(pixels);
        byte[] png = texture.EncodeToPNG();
        Object.DestroyImmediate(texture);
        if (File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(png))
            return;
        File.WriteAllBytes(path, png);
        AssetDatabase.ImportAsset(path);
    }

    // Each animated boss's attacks (see Enemy.Move). The golem: a smash into the ground in front of
    // it, and a boulder hurled at him. The harpy: a dive across at him. The yeti: a claw slash up close, and a chest
    // pound that shakes the ground both sides. The phoenix: fireballs at him, from its beak and
    // from below. The Shadow Man: a dash in at him; an element power (see ShadowElements); black
    // lightning called down where he stands, flying in a T.
    static Enemy.Move[] BossMoves(int boss, Art art)
    {
        Dictionary<string, Sprite[]> frames = art.bossFrames[boss];
        var none = new Sprite[0];
        return boss switch
        {
            1 => new[]
            {
                new Enemy.Move { frames = frames["Smash"], strikeFrame = 4, range = 2.6f, strikeOffset = new Vector2(1.6f, 0.3f), strikeSize = new Vector2(2.4f, 0.8f), effect = none, sound = 3 }, // its shock along the ground
                new Enemy.Move { frames = frames["BoulderThrow"], strikeFrame = 4, range = 8f, kind = Enemy.Kind.Lob, strikeOffset = new Vector2(1.1f, 0.5f), // where the drawn one leaves its hands
                                 effect = new[] { art.boulder }, effectScale = 2f, sound = 2 },
            },
            3 => new[]
            {
                new Enemy.Move { frames = frames["DashAttack"].Concat(frames["Dash"]).ToArray(), framesPerSecond = 8f, strikeFrame = 2, range = 7f, kind = Enemy.Kind.Through,
                                 effect = none, effectSpeed = 11f, sound = 2 },
            },
            2 => new[]
            {
                new Enemy.Move { frames = frames["Slash"], strikeFrame = 3, range = 2.8f, lunge = 1.2f, strikeOffset = new Vector2(1.3f, 0.9f), strikeSize = new Vector2(1.6f, 1.4f), effect = none, sound = 2 }, // stepping in
                new Enemy.Move { frames = frames["ChestPound"], strikeFrame = 6, range = 2.6f, strikeOffset = new Vector2(0f, 0.3f), strikeSize = new Vector2(5.6f, 0.8f), effect = none, sound = 3 },
            },
            4 => new[]
            {
                new Enemy.Move { frames = frames["FireballAhead"], strikeFrame = 4, range = 7f, kind = Enemy.Kind.Shot, strikeOffset = new Vector2(0.45f, 1.25f), // as the one at its beak leaves
                                 effect = art.giantFireball, effectScale = 0.45f, effectSpeed = 6f, effectAngle = -32f, sound = 2 },
                new Enemy.Move { frames = frames["FireballDown"], strikeFrame = 5, range = 7f, kind = Enemy.Kind.Shot, strikeOffset = new Vector2(0.6f, 0.65f),
                                 effect = art.giantFireball, effectScale = 0.45f, effectSpeed = 6f, effectAngle = -32f, sound = 2 },
            },
            _ => new[]
            {
                new Enemy.Move { frames = frames["Dash"], strikeFrame = 6, range = 4f, lunge = 3f, strikeOffset = new Vector2(0.9f, 0.9f), strikeSize = new Vector2(1.6f, 1.6f), effect = none, sound = 3 },
                new Enemy.Move { frames = frames["Element"], strikeFrame = 7, range = 9f, kind = Enemy.Kind.Element, strikeOffset = new Vector2(1.05f, 1.3f), effect = none, sound = 3 },
                new Enemy.Move { frames = frames["Summon"], strikeFrame = 6, range = 9f, kind = Enemy.Kind.Lightning, strikeSize = new Vector2(0.7f, 4f), effect = art.blackLightning, sound = 2 },
            },
        };
    }

    // An animated boss's walk, death and moves, as SetFields sets them (moves.Array.data[i].<field>).
    static (string, object)[] BossAnimationFields(int boss, Art art)
    {
        if (art.bossFrames[boss] == null)
            return new (string, object)[0];
        (_, string walk, _, string death) = BossAnimations[boss];
        Enemy.Move[] moves = BossMoves(boss, art);
        return moves.SelectMany((move, i) => typeof(Enemy.Move).GetFields().Select(field =>
                ($"moves.Array.data[{i}].{field.Name}", field.GetValue(move) is System.Enum kind ? (object)System.Convert.ToInt32(kind) : field.GetValue(move))))
            .Prepend(("moves.Array.size", (object)moves.Length))
            .Append(("walkFrames", (object)art.bossFrames[boss][walk]))
            .Append(("deathFrames", (object)(death != null ? art.bossFrames[boss][death] : new Sprite[0])))
            .ToArray();
    }

    // What's drawn of a sprite (not its whole canvas): its tight outline's bounds.
    static Vector2 DrawnSize(Sprite sprite) =>
        new Vector2(sprite.vertices.Max(v => v.x) - sprite.vertices.Min(v => v.x), sprite.vertices.Max(v => v.y) - sprite.vertices.Min(v => v.y));

    static float VisibleHeight(string path)
    {
        Color32[] pixels = ReadPixels(path, out int width, out _);
        int[] rows = Enumerable.Range(0, pixels.Length).Where(i => pixels[i].a > 0).Select(i => i / width).ToArray();
        return rows.Max() - rows.Min() + 1;
    }

    // A single sprite at this scale, its pivot in the middle of what's drawn (or at `pivot`).
    static Sprite ImportCentered(string path, float pixelsPerUnit, Vector2? pivot = null)
    {
        if (pivot == null) // (a frame may be empty: the poof's last)
        {
            Color32[] pixels = ReadPixels(path, out int width, out int rows);
            int[] drawn = Enumerable.Range(0, pixels.Length).Where(i => pixels[i].a > 0).ToArray();
            pivot = new Vector2((drawn.Min(i => i % width) + drawn.Max(i => i % width) + 1) * 0.5f / width,
                                (drawn.Min(i => i / width) + drawn.Max(i => i / width) + 1) * 0.5f / rows);
        }
        ConfigureSprite(path, pixelsPerUnit, pivot.Value, SpriteMeshType.Tight, Vector4.zero);
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    // Frames sized so the first one's visible pixels are `height` units tall (smooth: see ConfigureSprite).
    static Sprite[] ImportByHeight(string[] frames, float height, bool smooth = false)
    {
        Color32[] first = ReadPixels(frames[0], out int width, out _);
        int[] rows = Enumerable.Range(0, first.Length).Where(i => first[i].a > 0).Select(i => i / width).ToArray();
        return ImportAnimation(frames, (rows.Max() - rows.Min() + 1) / height, smooth: smooth);
    }

    // An animation's frames: the folder's PNGs in file-name order.
    static string[] PlayerFrames(string folder)
    {
        string[] frames = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.png").Select(path => path.Replace('\\', '/')).OrderBy(path => path).ToArray() : new string[0];
        if (frames.Length == 0)
            throw new FileNotFoundException($"No player frames in {folder}. Put the animation's PNGs there, named in the order they play.");
        return frames;
    }

    // Reads the raw file, so the result doesn't depend on its current import settings.
    static Color32[] ReadPixels(string path, out int width, out int height)
    {
        var texture = new Texture2D(2, 2);
        texture.LoadImage(File.ReadAllBytes(path));
        width = texture.width;
        height = texture.height;
        Color32[] pixels = texture.GetPixels32();
        Object.DestroyImmediate(texture);
        return pixels;
    }

    // The pink slash trails drawn on the attack frames aren't part of the knight.
    static bool IsSlashTrail(Color32 color) => color.r > 150 && color.b > 110 && color.r - color.g > 50;

    // Imports one animation's frames with one pivot for all of them: centered on his body
    // (the columns he fills through most of the animation) and at the lowest his boots
    // reach in it, so he stands on the ground and doesn't jump sideways between animations.
    // The pivot comes from pivotFrom's frames if given (his own, for the copies made of them).
    static Sprite[] ImportAnimation(string[] frames, float pixelsPerUnit, string[] pivotFrom = null, bool smooth = false)
    {
        int[] columnCounts = null;
        int width = 0, height = 0, lowest = int.MaxValue;
        foreach (string path in pivotFrom ?? frames)
        {
            Color32[] pixels = ReadPixels(path, out width, out height);
            columnCounts ??= new int[width];
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a == 0 || IsSlashTrail(pixels[i]))
                    continue;
                columnCounts[i % width]++;
                lowest = Mathf.Min(lowest, i / width);
            }
        }

        float minBodyColumn = columnCounts.Max() * BodyColumnThreshold;
        int bodyLeft = System.Array.FindIndex(columnCounts, count => count >= minBodyColumn);
        int bodyRight = System.Array.FindLastIndex(columnCounts, count => count >= minBodyColumn);
        var pivot = new Vector2((bodyLeft + bodyRight + 1) * 0.5f / width, (float)lowest / height);

        foreach (string path in frames)
            ConfigureSprite(path, pixelsPerUnit, pivot, SpriteMeshType.Tight, Vector4.zero, smooth);
        return frames.Select(AssetDatabase.LoadAssetAtPath<Sprite>).ToArray();
    }

    // ---------------------------------------------------------- retro pixel art
    //
    // The placeholder art is plain pixel art in a small fixed palette. Small sprites
    // (the ground block, spikes, map grass) are typed out below as rows of palette
    // letters, so you can edit them by hand; bigger ones are built from crisp pixel
    // shapes. Each art pixel is 2x2 of the player's pixels (50 per unit instead of
    // 100) for a chunkier retro look.
    //
    // Level 1's scenery is drawn to match the knight instead: small pixels, flat
    // colors and a thin black outline. At 150 per unit one art pixel is one screen
    // pixel at 1080p, about the size of the knight's own pixels at his scale.

    const int RetroPixelsPerUnit = 50;
    const int LevelPixelsPerUnit = 150;

    // The palette. Every placeholder sprite uses only these colors.
    static readonly Dictionary<char, Color32> Palette = new Dictionary<char, Color32>
    {
        ['.'] = new Color32(0, 0, 0, 0),                                                       // transparent
        ['k'] = Rgb(24, 20, 37),                                                               // outline
        ['w'] = Rgb(255, 255, 255), ['l'] = Rgb(196, 200, 216),                                // white, light gray
        ['S'] = Rgb(216, 220, 232),                                                            // pale stone (world spots, tinted)
        ['Y'] = Rgb(255, 236, 120), ['y'] = Rgb(248, 184, 40), ['o'] = Rgb(184, 104, 24),       // gold
        ['W'] = Rgb(164, 104, 60),                                                             // wood
        ['L'] = Rgb(236, 228, 206), ['N'] = Rgb(30, 32, 56),                                   // logo parchment, panel fill
        ['M'] = Rgb(206, 196, 168), ['Z'] = Rgb(110, 150, 200),                                // moon craters, open world's glow
        // Level 1: the grey aftermath of a war under an ash-choked sky, in flat, muted colors.
        // Each layer is darker than the sky behind it, the nearer the darker.
        ['a'] = Rgb(104, 96, 84), ['e'] = Rgb(66, 60, 56), ['f'] = Rgb(42, 38, 40),             // burnt grass and dead twigs: dry tips, base, char
        ['m'] = Rgb(56, 51, 53), ['p'] = Rgb(44, 40, 43), ['t'] = Rgb(30, 27, 31),              // scorched soil
        ['!'] = Rgb(104, 98, 96), [')'] = Rgb(46, 44, 52),                                       // sky, from the hazy horizon to the top
        ['i'] = Rgb(70, 66, 72), ['^'] = Rgb(44, 41, 48), ['8'] = Rgb(36, 33, 38),              // far mountains, castle ruins, near hills
        ['%'] = Rgb(28, 26, 32), ['&'] = Rgb(82, 78, 80), ['~'] = Rgb(110, 106, 106),           // dark openings, fallen stones, smoke
        ['P'] = Rgb(84, 82, 88), ['U'] = Rgb(64, 62, 68), ['x'] = Rgb(70, 60, 54),              // stone, weathered wood
        ['6'] = Rgb(150, 150, 156), ['7'] = Rgb(106, 106, 112),                                  // iron
        ['>'] = Rgb(86, 42, 40), [','] = Rgb(128, 122, 120),                                     // faded war-banner red, ash
        // Hearts: red, its shade and shine, and the human heart's blue veins.
        ['r'] = Rgb(150, 38, 44), ['d'] = Rgb(98, 26, 34), ['h'] = Rgb(204, 96, 90),
        ['V'] = Rgb(54, 50, 80), ['v'] = Rgb(74, 70, 104),
    };

    static Color32 Rgb(int r, int g, int b) => new Color32((byte)r, (byte)g, (byte)b, 255);

    static void DrawPlaceholderArt(Art art)
    {
        art.spikes = DrawSpikes();
        art.flagPole = DrawFlagPole();
        art.flag = DrawFlag();
        art.goal = DrawGoal();
        art.levelGround = DrawLevelGround("LevelGround", Palette['p'], Palette['t'], Palette['m'], Palette['f'], Palette['e'], Palette['a']);
        art.levelHillBig = DrawLevelHill("LevelHillBig", 480, 216, 60, new[] { 0.34f, 0.5f, 0.64f }, Palette['8']);
        art.levelHillSmall = DrawLevelHill("LevelHillSmall", 288, 138, 40, new[] { 0.55f }, Palette['8']);
        art.bush = DrawBush("Bush", Palette['f']);
        art.mountains = DrawMountains("Mountains", Palette['i']);
        DrawBiomeArt();
        art.ashSky = DrawSkyGradient("AshSky", Palette['!'], Palette[')']); // grey haze up to near black
        var sweeps = Sweeps.Select((sweep, territory) => DrawSweep(Territories[territory], sweep.bits, sweep.body, sweep.light, sweep.dark)).ToArray();
        art.sweepCovers = sweeps.Select(sweep => sweep.cover).ToArray();
        art.sweepGusts = sweeps.Select(sweep => sweep.gust).ToArray();
        art.ruinedCastle = DrawRuinedCastle();
        art.rubble = DrawRubble();
        art.smokePlume = DrawSmokePlume();
        art.sword = DrawSwordInGround();
        art.spear = DrawSpear();
        art.arrows = DrawArrows();
        art.shield = DrawBrokenShield();
        art.tornBanner = DrawTornBanner();
        art.wheel = DrawBrokenWheel();
        art.deadCampfire = DrawDeadCampfire();
        art.campfireSmoke = DrawCampfireSmoke();
        art.crow = DrawCrow();
        art.helmet = DrawHelmet();
        art.palisade = DrawBrokenPalisade();
        art.castleFloor = DrawCastleFloor("CastleFloor", Palette['U'], Palette['^'], Palette['P'], Palette['%'], Palette['&']);
        art.gateRuin = DrawGateRuin();
        art.castleWall = DrawCastleWall();
        art.pillar = DrawBrokenPillar("BrokenPillar", 360, Palette['U'], Palette['^'], Palette['P']);
        art.pillarStump = DrawBrokenPillar("PillarStump", 110, Palette['U'], Palette['^'], Palette['P']);
        art.fallenColumn = DrawFallenColumn("FallenColumn", Palette['U'], Palette['^']);
        art.tapestry = DrawTapestry();
        art.nodeBody = DrawNodeBody();
        art.nodeRing = DrawNodeRing();
        art.nodeGlow = DrawNodeGlow();
        art.shadow = DrawShadow();
        DrawArenaArt(art); // last: it uses World 0's castle floor and the territories' art
        DrawStageArt(art);
    }

    // ------------------------------------------------- level 1 art (the knight's style)
    //
    // Quiet, flat shapes in muted greys with no outlines, so only the knight is outlined
    // and he stands out. The further back a layer is, the closer its color is to the haze.

    // Grass blades stand this many rows above the ground's walking surface. The ground is
    // drawn in front of the knight, so they cover the soles of his boots.
    const int GroundBladeRows = 8;
    const float GroundBladeHeight = (float)GroundBladeRows / LevelPixelsPerUnit;

    // The ground block, drawn in Tiled mode as a 9-slice: the grass cap (top 24 rows,
    // blades included) and the 3-pixel edges stay put, and the 96x96 soil in the
    // middle repeats. Nothing crosses the tile's edges, so the repeats have no seams.
    // Colors: the soil, its dark edges and specks, and the grass: its shade (hanging into
    // the soil, and on the darker blades), its body and its tips. The ash's is burnt.
    static Sprite DrawLevelGround(string name, Color32 soil, Color32 soilDark, Color32 speck, Color32 shade, Color32 grass, Color32 tips)
    {
        const int tile = 96, edge = 3, cap = 24;
        const int width = edge * 2 + tile, height = edge + tile + cap;
        const int surface = height - GroundBladeRows; // blades start on this row
        var ground = new PixelArt(width, height);

        // Soil, darker along the sides and bottom, with a few specks.
        Shape solid = (x, y) => y < surface;
        ground.Fill(solid, soil);
        // (A pixel short of the 9-slice's edges: the repeating middle's neighbours are soil, so
        // no dark seams show between tiles when the camera zooms.)
        ground.Fill((x, y) => solid(x, y) && (x < edge - 1 || x > width - edge + 1 || y < edge - 1), soilDark);
        foreach ((int x, int y) in new[] { (12, 40), (48, 58), (70, 20), (90, 50), (30, 90), (55, 10), (82, 30) })
        {
            ground.Fill((px, py) => px >= x && px < x + 2 && py >= y && py < y + 2, speck);
            ground.Set(x + 1, y, soilDark);
        }

        // Burnt grass: 12 rows over the soil with dry tips, and char hanging into the soil.
        var random = new System.Random(5);
        int[] drips = Enumerable.Range(0, width).Select(_ => random.Next(0, 5)).ToArray();
        ground.Fill((x, y) => solid(x, y) && y >= surface - 12 - drips[(int)x] / 2, shade);
        ground.Fill((x, y) => solid(x, y) && y >= surface - 11, grass);
        ground.Fill((x, y) => solid(x, y) && y >= surface - 2, tips);

        // Blades: thin leaning spikes of grass above the surface, kept clear of the tile's edges.
        // About one in three is charred black.
        for (int x = edge + 4; x < edge + tile - 4; x += random.Next(4, 9))
        {
            int bladeHeight = random.Next(3, GroundBladeRows);
            float lean = random.Next(-1, 2);
            bool charred = random.Next(3) == 0;
            int left = x;
            Shape blade = (px, py) => py >= surface && py < surface + bladeHeight &&
                Mathf.Abs(px - (left + 1.5f + lean * (py - surface) / bladeHeight)) < 1.5f * (1f - (py - surface) / (bladeHeight + 1f));
            ground.Fill(blade, charred ? soilDark : grass);
            ground.Fill((px, py) => blade(px, py) && py >= surface + bladeHeight - 2, charred ? shade : tips);
        }

        return ground.Save(name, new Vector2(0.5f, 0.5f), new Vector4(edge, edge, edge, cap), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // Two iron spikes per 0.32-unit tile, set in an iron bar. The Spikes prefab tiles it.
    static Sprite DrawSpikes()
    {
        var spikes = new PixelArt(48, 48);
        foreach (float center in new[] { 12f, 36f })
        {
            Shape spike = (x, y) => y > 6f && y < 46f && Mathf.Abs(x - center) < (46f - y) * 0.25f;
            spikes.Fill(spike, Palette['7']);
            spikes.Fill((x, y) => spike(x, y) && x > center, Palette['6']);
        }
        spikes.Fill((x, y) => y < 7f, Palette['U']); // runs edge to edge so the tiles join
        return spikes.Save("Spike", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A wooden pole with an iron knob. Pivot at the bottom.
    static Sprite DrawFlagPole()
    {
        var pole = new PixelArt(14, 212);
        pole.Fill((x, y) => x > 4f && x < 10f && y < 199f, Palette['x']);
        pole.Fill(Ellipse(7f, 203f, 5f, 5f), Palette['7']);
        return pole.Save("FlagPole", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A cloth banner with a forked tail, holed in the battle. White so the checkpoint can tint it.
    // Pivot at the pole side.
    static Sprite DrawFlag()
    {
        var flag = new PixelArt(56, 38);
        Shape banner = (x, y) => x > 1f && x < 55f && y > 1f && y < 37f && !(x > 40f && Mathf.Abs(y - 19f) < (x - 40f) * 0.9f)
                                 && !Circle(22f, 24f, 2.5f)(x, y) && !Circle(33f, 11f, 2f)(x, y) && !(y < 6f && (int)x % 9 < 3); // battle holes, frayed hem
        flag.Fill(banner, Palette['w']);
        flag.Fill((x, y) => banner(x, y) && y < 11f, Palette['l']); // shaded lower edge
        return flag.Save("Flag", new Vector2(0f, 0.5f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // The goal: a small stone gatehouse that survived the battle, two battlements knocked
    // off, with a raised portcullis and two torches still burning. Pivot at the bottom.
    static Sprite DrawGoal()
    {
        var gate = new PixelArt(204, 262);
        Shape door = Or((x, y) => x > 62f && x < 142f && y < 130f, Ellipse(102f, 130f, 40f, 34f));
        // Battlements: five 20-pixel blocks; the second is gone and the fourth broken in half.
        Shape merlons = (x, y) => y >= 236f && x > 2f && x < 202f && (int)(x - 2f) / 20 % 2 == 0 &&
                                  (int)(x - 2f) / 40 != 1 && y < ((int)(x - 2f) / 40 == 3 ? 246f - (x - 122f) * 0.4f : 258f);
        Shape wall = (x, y) => (x > 2f && x < 202f && y < 236f || merlons(x, y)) && !door(x, y);
        gate.Fill(wall, Palette['U']);
        gate.Fill((x, y) => wall(x, y) && x > 184f, Palette['P']);
        gate.Fill((x, y) => wall(x, y) && (int)y % 18 == 0, Palette['^']); // courses of stone
        gate.Fill(door, Palette['t']);
        gate.Fill((x, y) => door(x, y) && y > 138f && ((int)x % 10 < 2 || (int)y % 12 < 2), Palette['7']); // portcullis
        foreach (float x in new[] { 40f, 164f })
        {
            gate.Fill((px, py) => Mathf.Abs(px - x) < 3f && py > 106f && py < 120f, Palette['x']);
            gate.Fill(Ellipse(x, 127f, 4f, 8f), Palette['y']);
            gate.Fill(Ellipse(x, 125f, 2f, 4f), Palette['Y']);
        }
        return gate.Save("Goal", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A low, uneven hill with a few trees on top (treeXs are fractions of the width), or
    // a heap of cloud the same size. Caps puts snow (or a cloud's bright rim) on its top
    // edges. Pivot at the bottom middle.
    static Sprite DrawLevelHill(string name, int width, int domeHeight, int treeHeight, float[] treeXs, Color32 color,
                                Trees trees = Trees.Dead, Color32? caps = null, bool cloud = false)
    {
        float treeScale = trees == Trees.Pine ? 1.6f : trees == Trees.Jungle ? 1.9f : 1f;
        var hill = new PixelArt(width, domeHeight + (int)(treeHeight * treeScale) + 4);
        float halfWidth = width * 0.5f;
        float Top(float x) => domeHeight * Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow((x - halfWidth) / halfWidth, 2)), 1.2f)
                              * (0.92f + 0.05f * Mathf.Sin(x * 0.045f) + 0.03f * Mathf.Sin(x * 0.13f));
        Shape mound = cloud ? Cloud(0f, 0f, width, domeHeight) : (Shape)((x, y) => y < Top(x));

        Shape[] treeShapes = trees == Trees.None || cloud ? new Shape[0]
            : treeXs.Select(fraction => width * fraction).Select(x => Tree(trees, x, Top(x) - 4f, treeHeight * treeScale)).ToArray();

        Shape whole = treeShapes.Length > 0 ? Or(mound, Or(treeShapes)) : mound;
        hill.Fill(whole, color);
        if (caps.HasValue)
            hill.Fill((x, y) => whole(x, y) && !whole(x, y + 5f), caps.Value);
        return hill.Save(name, new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // The trees a territory grows on its hills and along the ground.
    enum Trees { Dead, Pine, Jungle, None }

    static Shape Tree(Trees kind, float x, float bottom, float h) =>
        kind == Trees.Pine ? Pine(x, bottom, h) : kind == Trees.Jungle ? JungleTree(x, bottom, h) : DeadTree(x, bottom, h);

    // A jungle tree: a tall trunk under a broad canopy with vines hanging from it, h tall from (x, bottom).
    static Shape JungleTree(float x, float bottom, float h)
    {
        Shape Vine(float dx, float length) =>
            Stroke(new[] { new Vector2(x + h * dx, bottom + h * 0.68f), new Vector2(x + h * dx + 2f, bottom + h * (0.68f - length)) }, 2f);
        return Or(Stroke(new[] { new Vector2(x - h * 0.03f, bottom), new Vector2(x, bottom + h * 0.4f), new Vector2(x + h * 0.02f, bottom + h * 0.75f) }, Mathf.Max(4f, h * 0.055f)),
                  Ellipse(x, bottom + h * 0.81f, h * 0.36f, h * 0.19f), Ellipse(x - h * 0.2f, bottom + h * 0.69f, h * 0.2f, h * 0.13f), Ellipse(x + h * 0.22f, bottom + h * 0.71f, h * 0.19f, h * 0.12f),
                  Vine(-0.28f, 0.3f), Vine(-0.1f, 0.2f), Vine(0.14f, 0.34f), Vine(0.3f, 0.2f));
    }

    // A flat-bottomed heap of cloud filling the width x height box whose bottom-left corner is (left, bottom).
    static Shape Cloud(float left, float bottom, float width, float height)
    {
        (float x, float y, float radiusX, float radiusY)[] puffs =
            { (0.5f, 0.2f, 0.5f, 0.24f), (0.24f, 0.4f, 0.2f, 0.3f), (0.46f, 0.58f, 0.24f, 0.42f), (0.7f, 0.46f, 0.2f, 0.32f), (0.86f, 0.28f, 0.13f, 0.2f) };
        Shape heap = Or(puffs.Select(puff => Ellipse(left + width * puff.x, bottom + height * puff.y, width * puff.radiusX, height * puff.radiusY)).ToArray());
        return (x, y) => y >= bottom && heap(x, y);
    }

    // A bare, leaning dead tree with three broken branches, h tall from (x, bottom).
    static Shape DeadTree(float x, float bottom, float h)
    {
        Shape Branch(float fromY, float toX, float toY) =>
            Stroke(new[] { new Vector2(x + 2f * fromY, bottom + h * fromY), new Vector2(x + h * toX, bottom + h * toY) }, 2f);
        return Or(Stroke(new[] { new Vector2(x, bottom), new Vector2(x + 2f, bottom + h) }, 4f),
                  Branch(0.45f, -0.35f, 0.8f), Branch(0.6f, 0.3f, 0.92f), Branch(0.8f, 0.18f, 1.05f));
    }

    // A pine: a short trunk under three stacked tiers, h tall from (x, bottom).
    static Shape Pine(float x, float bottom, float h)
    {
        Shape Tier(float from, float to, float halfWidth) => (px, py) =>
            py >= bottom + h * from && py < bottom + h * to && Mathf.Abs(px - x) < halfWidth * h * (bottom + h * to - py) / (h * (to - from));
        return Or((px, py) => Mathf.Abs(px - x) < Mathf.Max(2f, h * 0.04f) && py >= bottom && py < bottom + h * 0.3f,
                  Tier(0.15f, 0.62f, 0.3f), Tier(0.38f, 0.82f, 0.24f), Tier(0.6f, 1f, 0.17f));
    }

    // A tree standing on the level's ground. Pivot at the bottom middle.
    static Sprite DrawLevelTree(string name, Color32 color, Trees kind, Color32? caps = null)
    {
        var art = new PixelArt(170, 230);
        Shape tree = Tree(kind, kind == Trees.Dead ? 80f : 85f, 0f, kind == Trees.Dead ? 200f : 226f);
        art.Fill(tree, color);
        if (caps.HasValue)
            art.Fill((x, y) => tree(x, y) && !tree(x, y + 5f), caps.Value);
        return art.Save(name, new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A shrub: dead, bare twigs fanning up from a low clump, or (leafy) a round clump of
    // leaves. Caps puts snow on top. Pivot in the middle; the clump reaches below it so the
    // shrub sits in the ground.
    static Sprite DrawBush(string name, Color32 color, bool leafy = false, Color32? caps = null)
    {
        var shrub = new PixelArt(198, 102);
        var root = new Vector2(99, 40);
        if (leafy)
        {
            Shape clump = Or(Ellipse(99f, 34f, 46f, 16f), Ellipse(68f, 46f, 28f, 20f), Ellipse(130f, 46f, 30f, 22f), Ellipse(98f, 60f, 34f, 24f));
            shrub.Fill(clump, color);
            if (caps.HasValue)
                shrub.Fill((x, y) => clump(x, y) && !clump(x, y + 6f), caps.Value);
        }
        else
        {
            shrub.Fill(Ellipse(99f, 32f, 34f, 12f), color);
            foreach (Vector2 tip in new[] { new Vector2(24, 60), new Vector2(42, 80), new Vector2(68, 96), new Vector2(96, 100), new Vector2(122, 90), new Vector2(152, 82), new Vector2(174, 62) })
            {
                Vector2 bend = Vector2.Lerp(root, tip, 0.55f) + new Vector2(0f, 6f);
                shrub.Fill(Stroke(new[] { root, bend, tip }, 3f), color);
                shrub.Fill(Stroke(new[] { bend, bend + new Vector2((tip.x - root.x) * 0.3f, 16f) }, 2f), color);
            }
        }
        return shrub.Save(name, new Vector2(0.5f, 0.5f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // Far mountains: a flat, hazy strip that tiles sideways along the whole level, so each
    // peak is measured around the strip and the two ends join up.
    // With clouds, the peaks are round, lower cloud tops over an unbroken bank instead.
    static Sprite DrawMountains(string name, Color32 color, Color32? caps = null, bool clouds = false)
    {
        const int width = 600, height = 270;
        (float x, float top, float halfWidth)[] peaks = { (70, 210, 160), (240, 260, 180), (400, 170, 130), (520, 230, 150) };
        float Offset(int i, float x) => Mathf.Repeat(x - peaks[i].x + width * 0.5f, width) - width * 0.5f;
        float PeakHeight(int i, float x) => clouds
            ? peaks[i].top * 0.62f * Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow(Offset(i, x) / (peaks[i].halfWidth * 0.75f), 2)))
            : peaks[i].top * (1f - Mathf.Abs(Offset(i, x)) / peaks[i].halfWidth);
        // Whole numbers of waves across the strip, so the roughness (or the clouds' scallops) tiles too.
        float Ridge(float x) => Enumerable.Range(0, peaks.Length).Max(i => PeakHeight(i, x)) + (clouds
            ? 30f + 12f * Mathf.Abs(Mathf.Sin(x * Mathf.PI * 9f / width))
            : 3f * Mathf.Sin(x * 2f * Mathf.PI * 23f / width) + 2f * Mathf.Sin(x * 2f * Mathf.PI * 41f / width));

        var mountains = new PixelArt(width, height);
        mountains.Fill((x, y) => y < Ridge(x), color);
        if (caps.HasValue)
            mountains.Fill((x, y) => y < Ridge(x) && (clouds ? y >= Ridge(x) - 8f : y >= Ridge(x) - 30f && Ridge(x) > 150f), caps.Value); // snow on the high peaks, or the clouds' bright rim
        return mountains.Save(name, new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // The ruined castle in the background, and where smoke still rises from it: these
    // pixels (x from the left, y from the bottom) are on its broken tops.
    const int RuinWidth = 600, RuinHeight = 420;
    static readonly Vector2[] RuinSmoke = { new Vector2(78, 278), new Vector2(336, 298) };

    // One of the ruined castle's pixels, in units from its pivot (the bottom middle).
    static Vector2 RuinPoint(Vector2 pixel) => new Vector2(pixel.x - RuinWidth * 0.5f, pixel.y) / LevelPixelsPerUnit;

    // A flat silhouette of a castle with broken towers, a collapsed wall, a breach and
    // dark, empty windows. Pivot at the bottom middle.
    static Sprite DrawRuinedCastle()
    {
        var ruin = new PixelArt(RuinWidth, RuinHeight);
        float Jag(float x, float seed) => 5f * Mathf.Sin(x * 0.41f + seed) + 4f * Mathf.Sin(x * 0.13f + seed * 3f);
        bool Merlon(float x) => (int)x % 22 < 12; // battlements: 12-pixel blocks, 10-pixel gaps

        Shape leftTower = (x, y) => x > 40f && x < 118f && y < 296f - (118f - x) * 0.45f + Jag(x, 1f); // sheared off
        Shape keep = (x, y) => x > 300f && x < 430f && (y < 300f + Jag(x, 2f) || x > 372f && (y < 352f || y < 376f && Merlon(x)));
        Shape curtain = (x, y) => x > 100f && x < 520f && y < (x > 225f && x < 300f ? 95f + Jag(x, 4f) : Merlon(x) ? 168f : 150f);
        Shape rightTower = (x, y) => x > 480f && x < 556f && y < 196f + Jag(x, 5f) * 1.5f;
        Shape breach = Or((x, y) => x > 150f && x < 196f && y < 70f, Ellipse(173f, 70f, 23f, 20f));
        ruin.Fill((x, y) => (leftTower(x, y) || keep(x, y) || curtain(x, y) || rightTower(x, y)) && !breach(x, y), Palette['^']);

        foreach ((float x, float y) in new[] { (79f, 196f), (79f, 116f), (336f, 220f), (336f, 140f), (401f, 290f), (401f, 214f), (518f, 118f) })
            ruin.Fill(Or((px, py) => Mathf.Abs(px - x) < 5f && py > y - 13f && py < y + 8f, Ellipse(x, y + 8f, 5f, 5f)), Palette['%']);
        return ruin.Save("RuinedCastle", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A pile of broken masonry blocks with a charred beam sticking out. Pivot at the bottom middle.
    static Sprite DrawRubble()
    {
        var rubble = new PixelArt(180, 84);
        rubble.Fill(Stroke(new[] { new Vector2(28, 18), new Vector2(150, 78) }, 9f), Palette['t']);
        (float x, float y, float halfWidth, float halfHeight, float degrees)[] blocks =
            { (40, 12, 24, 11, 4), (92, 16, 28, 15, -3), (142, 11, 24, 10, 6), (68, 36, 17, 10, -12), (112, 38, 15, 9, 9), (90, 54, 11, 7, -20) };
        foreach ((float x, float y, float halfWidth, float halfHeight, float degrees) in blocks)
        {
            Shape block = Box(x, y, halfWidth, halfHeight, degrees);
            rubble.Fill(block, Palette['&']);
            rubble.Fill((px, py) => block(px, py) && !block(px, py - 3f), Palette['^']); // shaded underside
        }
        return rubble.Save("Rubble", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A column of smoke rising from the smoldering ruins, widening and swaying as it climbs. Pivot at the bottom.
    static Sprite DrawSmokePlume()
    {
        const int width = 140, height = 420;
        float Center(float y) => width * 0.5f + 12f * Mathf.Sin(y * 0.02f) * y / height;
        float HalfWidth(float y) => 10f + y * 0.11f + 4f * Mathf.Sin(y * 0.15f);
        Shape column = (x, y) => y < height - 60f && Mathf.Abs(x - Center(y)) < HalfWidth(y);

        var smoke = new PixelArt(width, height);
        smoke.Fill(Or(column, Ellipse(Center(height - 60f), height - 60f, HalfWidth(height - 60f), 50f)), Palette['~']);
        return smoke.Save("SmokePlume", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // What the battle left behind. Each stands or lies on the ground with its bottom
    // few pixels sunk into the grass. Pivots at the bottom middle.

    // A sword stuck point-down in the ground, leaning a little.
    static Sprite DrawSwordInGround()
    {
        var sword = new PixelArt(36, 90);
        Shape blade = Stroke(new[] { new Vector2(17, 0), new Vector2(21, 58) }, 5f);
        sword.Fill(blade, Palette['7']);
        sword.Fill((x, y) => blade(x, y) && !blade(x + 2f, y), Palette['6']);
        sword.Fill(Stroke(new[] { new Vector2(9, 58), new Vector2(32, 62) }, 4f), Palette['7']);     // crossguard
        sword.Fill(Stroke(new[] { new Vector2(21, 62), new Vector2(22.5f, 78) }, 4f), Palette['x']); // grip
        sword.Fill(Circle(23f, 81f, 3.5f), Palette['7']);                                            // pommel
        return sword.Save("SwordInGround", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A spear thrown into the ground at an angle.
    static Sprite DrawSpear()
    {
        var spear = new PixelArt(42, 152);
        spear.Fill(Stroke(new[] { new Vector2(8, 0), new Vector2(31, 128) }, 3.5f), Palette['x']);
        spear.Fill(Stroke(new[] { new Vector2(30, 124), new Vector2(35, 148) }, 6f), Palette['7']);
        return spear.Save("Spear", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // Three arrows stuck in the ground, feathers up.
    static Sprite DrawArrows()
    {
        var arrows = new PixelArt(72, 58);
        foreach ((Vector2 from, Vector2 to) in new[]
        {
            (new Vector2(17, 0), new Vector2(8, 42)), (new Vector2(35, 0), new Vector2(37, 52)), (new Vector2(52, 0), new Vector2(63, 38)),
        })
        {
            arrows.Fill(Stroke(new[] { from, to }, 2.5f), Palette['x']);
            arrows.Fill(Stroke(new[] { Vector2.Lerp(from, to, 0.78f), to }, 5f), Palette[',']); // fletching
        }
        return arrows.Save("Arrows", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A round wooden shield lying in the grass, a bite broken out of its rim.
    static Sprite DrawBrokenShield()
    {
        var shield = new PixelArt(78, 50);
        Shape bite = Ellipse(66f, 30f, 12f, 11f);
        shield.Fill((x, y) => Ellipse(39f, 22f, 33f, 20f)(x, y) && !bite(x, y), Palette['7']);
        shield.Fill((x, y) => Ellipse(39f, 22f, 29f, 17f)(x, y) && !bite(x, y), Palette['x']);
        shield.Fill(Ellipse(40f, 24f, 7f, 5f), Palette['7']); // iron boss
        return shield.Save("BrokenShield", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A war banner on a leaning pole, torn, holed and scorched along the bottom.
    static Sprite DrawTornBanner()
    {
        var banner = new PixelArt(78, 182);
        banner.Fill(Stroke(new[] { new Vector2(14, 0), new Vector2(22, 172) }, 4f), Palette['x']);     // pole
        banner.Fill(Stroke(new[] { new Vector2(19, 160), new Vector2(64, 166) }, 3f), Palette['x']);   // crossbar
        Shape cloth = (x, y) => x > 24f && x < 60f && y < 160f + (x - 24f) * 0.13f && y > 84f + 12f * Mathf.Abs(Mathf.Sin(x * 0.45f)) + (x - 24f) * 0.5f
                                && !Ellipse(36f, 120f, 3f, 4f)(x, y) && !Ellipse(50f, 140f, 2.5f, 3f)(x, y)
                                && !Stroke(new[] { new Vector2(44, 96), new Vector2(54, 124) }, 2f)(x, y);
        banner.Fill(cloth, Palette['>']);
        banner.Fill((x, y) => cloth(x, y) && !cloth(x, y - 5f), Palette['t']); // scorched edge
        return banner.Save("TornBanner", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A broken cart wheel, with two spokes and part of its rim gone.
    static Sprite DrawBrokenWheel()
    {
        var wheel = new PixelArt(84, 84);
        float Angle(float x, float y) => Mathf.Repeat(Mathf.Atan2(y - 40f, x - 42f) * Mathf.Rad2Deg, 360f);
        wheel.Fill((x, y) => Ring(42f, 40f, 29f, 36f)(x, y) && !(Angle(x, y) > 300f && Angle(x, y) < 345f), Palette['x']);
        foreach (float degrees in new[] { 30f, 90f, 150f, 210f })
        {
            var end = new Vector2(42f, 40f) + 31f * new Vector2(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));
            wheel.Fill(Stroke(new[] { new Vector2(42, 40), end }, 4f), Palette['x']);
        }
        wheel.Fill(Circle(42f, 40f, 7f), Palette['x']);
        return wheel.Save("BrokenWheel", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A dead campfire: a ring of stones around burnt-out logs and ash. Pivot at the bottom middle.
    static Sprite DrawDeadCampfire()
    {
        var campfire = new PixelArt(96, 40);
        campfire.Fill(Ellipse(48f, 10f, 30f, 7f), Palette[',']); // ash
        foreach ((Vector2 from, Vector2 to) in new[] { (new Vector2(26, 8), new Vector2(66, 26)), (new Vector2(70, 8), new Vector2(32, 24)), (new Vector2(40, 6), new Vector2(58, 30)) })
            campfire.Fill(Stroke(new[] { from, to }, 6f), Palette['t']);
        foreach ((float x, float y) in new[] { (10f, 9f), (22f, 5f), (38f, 4f), (56f, 4f), (72f, 5f), (85f, 9f) })
            campfire.Fill(Ellipse(x, y + 2f, 7f, 5f), Palette['&']);
        return campfire.Save("DeadCampfire", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // The thin wisp of smoke still curling up from a dead campfire. Pivot at the bottom.
    static Sprite DrawCampfireSmoke()
    {
        const int width = 40, height = 170;
        var smoke = new PixelArt(width, height);
        smoke.Fill((x, y) => y < height - 2f && Mathf.Abs(x - (width * 0.5f + 8f * Mathf.Sin(y * 0.05f) * y / height)) < 2f + y * 0.04f, Palette['~']);
        return smoke.Save("CampfireSmoke", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A crow perched, facing right: a plain dark silhouette. Pivot at its feet.
    static Sprite DrawCrow()
    {
        var crow = new PixelArt(34, 26);
        crow.Fill(Or(Ellipse(15f, 11f, 10f, 6f), Circle(25f, 17f, 4.5f), Stroke(new[] { new Vector2(6, 12), new Vector2(1, 8) }, 4f),
                     Stroke(new[] { new Vector2(28, 17), new Vector2(33, 15) }, 2.5f),                                       // beak
                     Stroke(new[] { new Vector2(14, 5), new Vector2(14, 0) }, 1.5f), Stroke(new[] { new Vector2(18, 5), new Vector2(18, 0) }, 1.5f)), // legs
                  Palette['k']);
        return crow.Save("Crow", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A dented iron helmet with a nose guard, lying in the grass.
    static Sprite DrawHelmet()
    {
        var helmet = new PixelArt(40, 28);
        Shape dome = (x, y) => y > 4f && Ellipse(20f, 5f, 15f, 19f)(x, y) && !Circle(31f, 20f, 4f)(x, y); // dent
        helmet.Fill(dome, Palette['U']);
        helmet.Fill((x, y) => dome(x, y) && y < 9f, Palette['^']);                                     // rim
        helmet.Fill(Stroke(new[] { new Vector2(20, 9), new Vector2(20, 1) }, 3f), Palette['^']);      // nose guard
        return helmet.Save("Helmet", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A stretch of palisade: sharpened stakes, some broken off, some knocked crooked, and a
    // snapped cross rail. Pivot at the bottom middle.
    static Sprite DrawBrokenPalisade()
    {
        var palisade = new PixelArt(160, 96);
        (float x, float top, float lean, bool broken)[] stakes =
            { (14, 84, -4, false), (36, 90, 0, false), (58, 52, 2, true), (80, 86, 6, false), (104, 40, -2, true), (128, 80, 14, false), (148, 70, 4, false) };
        foreach ((float x, float top, float lean, bool broken) in stakes)
        {
            Shape stake = (px, py) => py < top && Mathf.Abs(px - (x + lean * py / top)) < (broken ? 6f : Mathf.Min(6f, (top - py) * 0.5f))
                                      && !(broken && py > top - 8f && (int)(px - x) % 4 < 2); // jagged break
            palisade.Fill(stake, Palette['x']);
            palisade.Fill((px, py) => stake(px, py) && py > top - 14f, Palette['t']); // charred tips
        }
        palisade.Fill(Stroke(new[] { new Vector2(4, 38), new Vector2(66, 44) }, 6f), Palette['x']);   // cross rail, snapped
        palisade.Fill(Stroke(new[] { new Vector2(96, 30), new Vector2(156, 36) }, 6f), Palette['x']);
        return palisade.Save("BrokenPalisade", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // ------------------------------------------------- the levels' opening sweeps

    // What blows across the screen when a level opens (see LevelIntro), by territory in
    // MapWorlds order: ash, leaves, snow, wind, embers. Its body color, and a lighter and
    // a darker one for the streaks and loose bits in it.
    static readonly (char bits, Color32 body, Color32 light, Color32 dark)[] Sweeps =
    {
        ('a', Rgb(118, 112, 110), Rgb(164, 158, 154), Rgb(82, 76, 76)),
        ('l', Rgb(62, 98, 58), Rgb(112, 150, 80), Rgb(40, 66, 44)),
        ('s', Rgb(226, 234, 244), Rgb(250, 252, 255), Rgb(178, 194, 216)),
        ('w', Rgb(214, 226, 240), Rgb(250, 252, 255), Rgb(168, 186, 212)),
        ('e', Rgb(206, 96, 44), Rgb(248, 196, 96), Rgb(128, 44, 34)),
    };

    // A sweep is drawn at 8 canvas units to the pixel. Its cover is solid for wider than
    // any screen, with a tail on its left where it breaks up.
    const int SweepPixel = 8, SweepSolid = 360, SweepTail = 200, SweepHeight = 135;

    // One territory's sweep: the cover (solid on the right, breaking up into streaks and
    // loose bits on the left) and the gust (loose bits only) that blows through after it.
    static (Sprite cover, Sprite gust) DrawSweep(string name, char bits, Color32 body, Color32 light, Color32 dark)
    {
        var random = new System.Random(name.Sum(letter => letter)); // the same every build
        const int width = SweepTail + SweepSolid;
        var cover = new PixelArt(width, SweepHeight);
        var gust = new PixelArt(width, SweepHeight);

        // The cover's left edge: bands of rows reaching different distances back, like streaks.
        var edge = new int[SweepHeight];
        for (int y = 0; y < SweepHeight;)
        {
            int rows = random.Next(1, 5), reach = random.Next(0, SweepTail * 2 / 3);
            for (int row = 0; row < rows && y < SweepHeight; row++, y++)
            {
                edge[y] = SweepTail - reach + (row == 0 || row == rows - 1 ? reach / 4 : 0) + random.Next(0, 6); // a band's outer rows fall short
                for (int x = edge[y]; x < width; x++)
                    cover.Set(x, y, body);
            }
        }

        // Streaks along its body, so it reads as moving.
        for (int i = 0; i < 300; i++)
        {
            int y = random.Next(0, SweepHeight), start = random.Next(0, width), length = random.Next(12, 90);
            Color32 color = random.Next(2) == 0 ? light : dark;
            for (int x = Mathf.Max(start, edge[y]); x < start + length; x++)
                cover.Set(x, y, color);
        }

        void Bit(PixelArt art, int x, int y)
        {
            Color32 color = random.Next(3) switch { 0 => light, 1 => dark, _ => body };
            switch (bits)
            {
                case 'w': // a streak of wind
                    for (int dx = 0, length = random.Next(10, 46); dx < length; dx++)
                        art.Set(x + dx, y, color);
                    break;
                case 'l': // a leaf: a short slanted dash, two pixels thick
                    for (int i = 0, slant = random.Next(-1, 2); i < 4; i++)
                    {
                        art.Set(x + i, y + i * slant / 2, color);
                        art.Set(x + i, y + i * slant / 2 + 1, color);
                    }
                    break;
                case 's': // a snowflake: a dot, or a small cross
                    art.Set(x, y, color);
                    if (random.Next(3) == 0)
                    {
                        art.Set(x - 1, y, color);
                        art.Set(x + 1, y, color);
                        art.Set(x, y - 1, color);
                        art.Set(x, y + 1, color);
                    }
                    break;
                default: // an ember, or a fleck of ash: a pixel or two
                    art.Set(x, y, color);
                    if (random.Next(2) == 0)
                        art.Set(x + 1, y, color);
                    if (random.Next(4) == 0)
                        art.Set(x, y + 1, color);
                    break;
            }
        }

        // Loose bits: thick just behind the cover and thinning out, and all through the gust.
        for (int i = 0; i < 420; i++)
        {
            float back = (float)random.NextDouble();
            Bit(cover, (int)(SweepTail * (1f - back * back)) - 20, random.Next(0, SweepHeight));
        }
        for (int i = 0; i < 380; i++)
            Bit(gust, random.Next(0, width), random.Next(0, SweepHeight));

        return (cover.Save(name + "SweepCover", new Vector2(0.5f, 0.5f)), gust.Save(name + "SweepGust", new Vector2(0.5f, 0.5f)));
    }

    // ------------------------------------------------- the boss arenas' art

    static void DrawArenaArt(Art art)
    {
        // Inside each castle: its hall's wall (stone, mortar, window trim, banner and its trim,
        // and how wide the windows are) and its floor. The forest's is the stronghold, its
        // walls broken (see CreateArenaBackdrop); the ice's floor is slippery ice.
        art.arenaWalls = new Sprite[Territories.Length];
        art.arenaFloors = new Sprite[Territories.Length];
        art.arenaWalls[2] = DrawHallWall("IceHall", Rgb(150, 180, 210), Rgb(112, 142, 178), Rgb(206, 228, 244), Rgb(56, 86, 136), Rgb(220, 234, 248), 70f);
        art.arenaWalls[3] = DrawHallWall("SkyHall", Rgb(226, 222, 212), Rgb(192, 186, 176), Rgb(198, 160, 72), Rgb(236, 232, 222), Rgb(198, 160, 72), 96f);
        art.arenaWalls[4] = DrawHallWall("LavaHall", Rgb(58, 46, 52), Rgb(38, 30, 36), Rgb(92, 70, 64), Rgb(122, 32, 28), Rgb(214, 120, 64), 70f);
        art.arenaFloors[1] = art.castleFloor;
        // Outside each castle: its front (stone, mortar, trim, banner and its trim).
        art.castleFronts = new Sprite[Territories.Length];
        art.castleFronts[1] = DrawCastleFront("StrongholdFront", Rgb(108, 116, 100), Rgb(78, 86, 72), Rgb(140, 148, 124), Rgb(52, 104, 58), Rgb(196, 184, 112));
        art.castleFronts[2] = DrawCastleFront("IceCastleFront", Rgb(150, 180, 210), Rgb(112, 142, 178), Rgb(206, 228, 244), Rgb(56, 86, 136), Rgb(220, 234, 248));
        art.castleFronts[3] = DrawCastleFront("SkyCastleFront", Rgb(226, 222, 212), Rgb(192, 186, 176), Rgb(236, 232, 222), Rgb(198, 160, 72), Rgb(236, 232, 222));
        art.castleFronts[4] = DrawCastleFront("LavaCastleFront", Rgb(58, 46, 52), Rgb(38, 30, 36), Rgb(92, 70, 64), Rgb(122, 32, 28), Rgb(214, 120, 64));
        art.arenaFloors[2] = DrawIceFloor();
        art.arenaFloors[3] = DrawCastleFloor("SkyFloor", Rgb(206, 202, 192), Rgb(170, 164, 154), Rgb(232, 228, 220), Rgb(150, 146, 140), Rgb(198, 160, 72));
        art.arenaFloors[4] = DrawCastleFloor("LavaFloor", Rgb(52, 42, 46), Rgb(34, 26, 30), Rgb(78, 62, 62), Rgb(26, 20, 22), Rgb(150, 70, 40));
        art.slash = DrawSlash("Slash", 13f, Rgb(12, 10, 14));
        art.slashGlow = DrawSlash("SlashGlow", 6f, Rgb(255, 255, 255)); // white, so each arena tints it
        art.slashCore = DrawSlash("SlashCore", 1.6f, Rgb(255, 255, 255));
        DrawFinisherBits(art);
        art.icePeaks = DrawIcePeaks();
        art.lavaSea = DrawLavaSea();
        art.lavaArenaSky = DrawSkyGradient("LavaArenaSky", Rgb(104, 54, 42), Rgb(26, 18, 20));  // thick with smoke
        art.skyArenaSky = DrawSkyGradient("SkyArenaSky", Rgb(204, 228, 248), Rgb(52, 104, 186)); // nothing but blue and light
        art.smokePuff = DrawSmokePuff();
        art.smokeHaze = DrawHazeBand("SmokeHaze", Rgb(40, 32, 32), 130);
        art.lavaGlow = DrawHazeBand("LavaGlow", Rgb(232, 110, 48), 120);
        art.sun = DrawSunGlow();
        art.lightRays = DrawLightRays();
    }

    // The territories' stage pieces: the forest's bounce mushroom (pivot under its stem), the
    // ice's icicle (pivot at its root), the lava's geyser vent (pivot under it) and the lava
    // filling its pits (tiles sideways, pivot under it), the sky's updraft streak (white,
    // fading out downward; tinted and stretched for the column), and the
    // ledges that give way (pivot in the middle of the top, where he stands): the forest's
    // mossy stone slab, the sky's cloud, the lava's crust with the lava glowing through.
    static void DrawStageArt(Art art)
    {
        Color32 outline = Rgb(26, 18, 30);
        var mushroom = new PixelArt(150, 110);
        Shape cap = (x, y) => y >= 48f && Ellipse(75f, 48f, 70f, 56f)(x, y);
        mushroom.Fill((x, y) => Mathf.Abs(x - 75f) < 16f + (48f - y) * 0.1f && y < 52f, Rgb(226, 214, 186));       // the stem, flaring at the foot
        mushroom.Fill((x, y) => Mathf.Abs(x - 75f) < 16f && y < 52f && x > 81f, Rgb(190, 176, 150));
        mushroom.Fill(cap, Rgb(146, 58, 150));
        mushroom.Fill((x, y) => cap(x, y) && y > 48f + 56f * 0.55f && x < 70f, Rgb(186, 96, 190));                // lit from the top left
        mushroom.Fill((x, y) => cap(x, y) && y < 56f, Rgb(92, 34, 92));                                            // the gills' shadow
        foreach ((float cx, float cy, float r) in new[] { (40f, 70f, 8f), (75f, 90f, 9f), (106f, 72f, 7f), (58f, 62f, 5f), (95f, 60f, 5f) })
            mushroom.Fill((x, y) => cap(x, y) && Circle(cx, cy, r)(x, y), Rgb(240, 214, 244));                    // glowing spots
        mushroom.Outline(outline);
        art.mushroom = mushroom.Save("Mushroom", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);

        var icicle = new PixelArt(36, 96);
        Shape spike = (x, y) => Mathf.Abs(x - 18f) < 16f * y / 96f;
        icicle.Fill(spike, Rgb(168, 212, 242));
        icicle.Fill((x, y) => spike(x, y) && x < 18f - 9f * y / 96f, Rgb(236, 248, 255));
        icicle.Fill((x, y) => spike(x, y) && x > 18f + 9f * y / 96f, Rgb(108, 158, 208));
        art.icicle = icicle.Save("Icicle", new Vector2(0.5f, 1f), pixelsPerUnit: LevelPixelsPerUnit);

        var vent = new PixelArt(120, 36);
        vent.Fill((x, y) => Ellipse(60f, 0f, 58f, 32f)(x, y), Rgb(48, 36, 38));
        vent.Fill((x, y) => Ellipse(60f, 0f, 58f, 32f)(x, y) && x < 50f && y > 12f, Rgb(72, 56, 56));
        vent.Fill((x, y) => Ellipse(60f, 26f, 22f, 7f)(x, y), Rgb(240, 112, 40));
        vent.Fill((x, y) => Ellipse(60f, 26f, 12f, 4f)(x, y), Rgb(255, 214, 110));
        art.vent = vent.Save("GeyserVent", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);

        var lava = new PixelArt(150, 60);
        Shape surface = (x, y) => y < 50f + 4f * Mathf.Sin(x * 2f * Mathf.PI / 75f);
        lava.Fill(surface, Rgb(226, 92, 30));
        lava.Fill((x, y) => surface(x, y) && y > 40f + 4f * Mathf.Sin(x * 2f * Mathf.PI / 75f), Rgb(255, 176, 64));  // the bright top
        foreach ((float cx, float cy, float r) in new[] { (30f, 20f, 9f), (100f, 28f, 7f), (128f, 10f, 6f) })
            lava.Fill((x, y) => Ellipse(cx, cy, r * 1.8f, r)(x, y), Rgb(160, 46, 22));                               // cooling crust
        art.lavaPool = lava.Save("LavaPool", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);

        var body = new PixelArt(150, 150); // below the lava's top, tiling every way
        body.Fill((x, y) => true, Rgb(214, 82, 28));
        foreach ((float cx, float cy, float r) in new[] { (30f, 110f, 10f), (95f, 70f, 13f), (50f, 30f, 8f), (120f, 125f, 7f), (125f, 25f, 9f) })
            body.Fill(Ellipse(cx, cy, r * 1.8f, r), Rgb(168, 50, 22));
        foreach ((float cx, float cy) in new[] { (70f, 120f), (20f, 60f), (110f, 45f), (75f, 15f) })
            body.Fill(Circle(cx, cy, 3f), Rgb(255, 170, 70));
        art.lavaBody = body.Save("LavaBody", new Vector2(0.5f, 1f), pixelsPerUnit: LevelPixelsPerUnit);

        var cave = new PixelArt(300, 300); // the ice cave's back wall, dark ice in facets, tiling every way
        cave.Fill((x, y) => true, Rgb(36, 54, 88));
        foreach ((float cx, float cy, float w, float h, float turn) in new[] { (60f, 70f, 34f, 18f, 30f), (200f, 50f, 40f, 16f, -20f), (140f, 160f, 30f, 22f, 60f), (240f, 220f, 36f, 14f, 10f), (50f, 240f, 28f, 20f, -40f), (150f, 260f, 22f, 12f, 80f) })
        {
            cave.Fill(Box(cx, cy, w, h, turn), Rgb(52, 78, 120));
            cave.Fill(Box(cx - 3f, cy + 3f, w * 0.5f, h * 0.35f, turn), Rgb(92, 132, 184)); // its lit edge
        }
        art.caveWall = cave.Save("IceCaveWall", new Vector2(0.5f, 1f), pixelsPerUnit: LevelPixelsPerUnit);
        art.hurler = DrawHurler();

        var streak = new PixelArt(6, 60);
        streak.Fill((x, y) => x >= 1f && x < 5f, new Color32(255, 255, 255, 255));
        streak.Fill((x, y) => x >= 1f && x < 5f && y < 30f, new Color32(255, 255, 255, 130));
        streak.Fill((x, y) => x >= 1f && x < 5f && y < 12f, new Color32(255, 255, 255, 50));
        art.windStreak = streak.Save("WindStreak", new Vector2(0.5f, 0.5f), pixelsPerUnit: LevelPixelsPerUnit);

        art.crumblingLedges = new Sprite[Territories.Length];
        var slab = new PixelArt(225, 45);
        slab.Fill((x, y) => true, Rgb(120, 124, 108));
        slab.Fill((x, y) => (int)y % 15 == 0 || ((int)x + (int)y / 15 % 2 * 37) % 75 == 0, Rgb(84, 88, 76));        // its blocks
        slab.Fill(Stroke(new[] { new Vector2(60f, 0f), new Vector2(70f, 18f), new Vector2(64f, 34f) }, 2f), Rgb(56, 58, 50)); // cracks
        slab.Fill(Stroke(new[] { new Vector2(160f, 44f), new Vector2(150f, 24f), new Vector2(166f, 8f) }, 2f), Rgb(56, 58, 50));
        slab.Fill((x, y) => y > 38f || y > 30f && ((int)x * 7 % 11) < 4, Rgb(76, 118, 58));                          // moss over the top, dripping
        slab.Outline(outline);
        art.crumblingLedges[1] = slab.Save("CrumblingSlab", new Vector2(0.5f, 1f), pixelsPerUnit: LevelPixelsPerUnit);

        var cloud = new PixelArt(225, 64);
        Shape puff = Cloud(2f, 2f, 221f, 60f);
        cloud.Fill(puff, Rgb(244, 246, 250));
        cloud.Fill((x, y) => puff(x, y) && y < 18f, Rgb(204, 214, 232));
        cloud.Outline(Rgb(150, 164, 196));
        art.crumblingLedges[3] = cloud.Save("CrumblingCloud", new Vector2(0.5f, 0.8f), pixelsPerUnit: LevelPixelsPerUnit);

        var crust = new PixelArt(225, 45);
        crust.Fill((x, y) => y > 6f || ((int)x * 13 % 17) < 9, Rgb(54, 42, 44));
        crust.Fill((x, y) => y > 36f, Rgb(74, 58, 58));
        foreach (Vector2[] crack in new[] { new[] { new Vector2(30f, 0f), new Vector2(46f, 20f), new Vector2(40f, 40f) }, new[] { new Vector2(110f, 6f), new Vector2(124f, 26f), new Vector2(150f, 30f) }, new[] { new Vector2(190f, 0f), new Vector2(180f, 22f), new Vector2(196f, 40f) } })
            crust.Fill(Stroke(crack, 3f), Rgb(240, 112, 40));                                                       // the lava glowing through
        crust.Outline(outline);
        art.crumblingLedges[4] = crust.Save("CrumblingCrust", new Vector2(0.5f, 1f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // The forest's Stone Hurler, facing right: a hunched heap of mossy stone with glowing eyes.
    // Standing, then its throw: reaching down for a boulder, lifting it, holding it overhead,
    // throwing it (gone from its hands) and recovering. Pivot between its feet.
    static Sprite[] DrawHurler()
    {
        Color32 stone = Rgb(112, 116, 104), dark = Rgb(78, 82, 72), light = Rgb(150, 154, 138), moss = Rgb(78, 122, 58);
        (Vector2 back, Vector2 front, bool holding, float crouch)[] poses =
        {
            (new Vector2(64f, 52f), new Vector2(138f, 52f), false, 0f),
            (new Vector2(112f, 26f), new Vector2(150f, 26f), true, 10f),
            (new Vector2(104f, 98f), new Vector2(142f, 98f), true, 4f),
            (new Vector2(84f, 172f), new Vector2(120f, 172f), true, 0f),
            (new Vector2(160f, 120f), new Vector2(176f, 108f), false, 0f),
            (new Vector2(128f, 70f), new Vector2(152f, 70f), false, 2f),
        };
        var frames = new Sprite[poses.Length];
        for (int f = 0; f < poses.Length; f++)
        {
            (Vector2 back, Vector2 front, bool holding, float c) = poses[f];
            var art = new PixelArt(200, 220);
            Shape legs = Or(Box(82f, 18f, 11f, 18f, 0f), Box(118f, 18f, 11f, 18f, 0f));
            Shape torso = Ellipse(98f, 82f - c, 44f, 48f), head = Ellipse(112f, 134f - c, 22f, 18f);
            Shape backArm = Or(Stroke(new[] { new Vector2(76f, 108f - c), back }, 20f), Circle(back.x, back.y, 13f));
            Shape frontArm = Or(Stroke(new[] { new Vector2(122f, 108f - c), front }, 22f), Circle(front.x, front.y, 14f));
            Vector2 rockAt = (back + front) * 0.5f + new Vector2(0f, 14f);
            Shape rock = (x, y) => holding && Ellipse(rockAt.x, rockAt.y, 26f, 22f)(x, y);

            art.Fill(backArm, dark);
            art.Fill(legs, dark);
            art.Fill(torso, stone);
            art.Fill((x, y) => torso(x, y) && x < 84f && y > 90f - c, light);                               // lit from the top left
            art.Fill(head, stone);
            art.Fill((x, y) => (torso(x, y) || head(x, y)) && (int)(x * 3f + y * 7f) % 23 == 0, dark);       // pitted
            art.Fill((x, y) => torso(x, y) && y > 112f - c || head(x, y) && y > 144f - c, moss);             // moss on its shoulders and head
            art.Fill(Or(Circle(118f, 136f - c, 3.5f), Circle(128f, 135f - c, 3f)), Rgb(230, 240, 120));
            art.Fill(rock, Rgb(128, 120, 108));
            art.Fill((x, y) => rock(x, y) && x < rockAt.x - 6f && y > rockAt.y, Rgb(160, 152, 138));
            art.Fill(Or(Stroke(new[] { new Vector2(122f, 108f - c), front }, 28f), Circle(front.x, front.y, 17f)), Rgb(26, 18, 30)); // its rim, against the body
            art.Fill(frontArm, Rgb(130, 134, 120));
            art.Outline(Rgb(26, 18, 30));
            frames[f] = art.Save($"Hurler{f}", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
        }
        return frames;
    }

    // A castle hall's wall seen from inside: a strip that tiles sideways, in courses of
    // stone, with two tall arched windows (the territory shows through them) framed in trim,
    // and a banner hanging between them. Tall enough to fill the boss arena's opening shot.
    // Pivot at the bottom middle.
    static Sprite DrawHallWall(string name, Color32 stone, Color32 mortar, Color32 trim, Color32 banner, Color32 bannerTrim, float windowHalfWidth)
    {
        const int width = 600, height = 1000, sill = 90, springing = 400; // the arches start curving at springing
        var wall = new PixelArt(width, height);

        Shape Window(float grow) => (x, y) =>
        {
            float dx = Mathf.Abs(Mathf.Repeat(x, 300f) - 150f); // windows at 150 and 450
            return y > sill - grow && (y < springing && dx < windowHalfWidth + grow || new Vector2(dx, y - springing).magnitude < windowHalfWidth + grow);
        };
        Shape opening = Window(0f), frame = Window(10f);
        wall.Fill((x, y) => !opening(x, y), stone);
        wall.Fill((x, y) => !frame(x, y) && ((int)y % 24 == 0 || ((int)x + (int)y / 24 % 2 * 24) % 48 == 0), mortar); // courses, joints offset on alternate ones
        wall.Fill((x, y) => frame(x, y) && !opening(x, y), trim);
        wall.Fill((x, y) => frame(x, y) && !opening(x, y) && y < sill && y >= sill - 10, Darken(trim, 0.8f)); // the sill

        // The banners, at 0 and 300 (so the strip's ends meet in the middle of one): a rod,
        // the cloth with trimmed edges and a round emblem, and a swallowtail.
        float FromBanner(float x) => Mathf.Abs(Mathf.Repeat(x + 150f, 300f) - 150f);
        wall.Fill((x, y) => FromBanner(x) < 36f && y >= 640f && y < 648f, Darken(trim, 0.7f));
        Shape cloth = (x, y) => FromBanner(x) < 28f && y < 640f && y > 270f + 46f * (1f - FromBanner(x) / 28f);
        wall.Fill(cloth, banner);
        wall.Fill((x, y) => cloth(x, y) && (FromBanner(x) > 22f || Circle(0f, 560f, 13f)(FromBanner(x), y) && !Circle(0f, 560f, 8f)(FromBanner(x), y)), bannerTrim);
        return wall.Save(name, new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A boss castle from outside: its front wall between two towers, all crenellated, in
    // courses of stone, with arrow slits in the towers, a banner either side, and in the middle
    // its great arched double doors, shut (see BossGate). The doors stand on the ground 45
    // pixels up. Tall enough to fill the level's opening shot. Pivot at the bottom middle.
    static Sprite DrawCastleFront(string name, Color32 stone, Color32 mortar, Color32 trim, Color32 banner, Color32 bannerTrim)
    {
        const int width = 900, height = 1050, ground = 45, halfDoor = 110, springing = ground + 230;
        Color32 wood = Rgb(92, 58, 36), darkWood = Rgb(62, 38, 24), iron = Rgb(46, 44, 48), slit = Rgb(20, 16, 20);
        var front = new PixelArt(width, height);

        Shape Crenellated(float left, float right, float top, float merlon) => (x, y) =>
            x >= left && x < right && (y < top || y < top + merlon && (int)((x - left) / merlon) % 2 == 0);
        Shape wall = Crenellated(120f, 780f, 900f, 40f);
        Shape leftTower = Crenellated(0f, 170f, 1000f, 34f), rightTower = Crenellated(730f, 900f, 1000f, 34f);
        Shape tower = (x, y) => leftTower(x, y) || rightTower(x, y);
        Shape Doorway(float grow) => (x, y) =>
            y > ground - grow && (y < springing && Mathf.Abs(x - 450f) < halfDoor + grow || new Vector2(x - 450f, y - springing).magnitude < halfDoor + grow);
        Shape door = Doorway(0f), arch = Doorway(16f);

        front.Fill(wall, stone);
        front.Fill(tower, Darken(stone, 0.88f)); // in front of the wall
        front.Fill((x, y) => (wall(x, y) || tower(x, y)) && !arch(x, y) && ((int)y % 24 == 0 || ((int)x + (int)y / 24 % 2 * 24) % 48 == 0), mortar);
        front.Fill((x, y) => tower(x, y) && (int)y % 24 == 0, Darken(mortar, 0.88f));
        foreach (float slitX in new[] { 85f, 815f })
            front.Fill((x, y) => Mathf.Abs(x - slitX) < 5f && (y > 560f && y < 660f || y > 300f && y < 380f), slit);

        // The arch's stones, then the doors: planks, the seam where they meet, two iron bands
        // and a ring on each.
        front.Fill((x, y) => arch(x, y) && !door(x, y), trim);
        front.Fill((x, y) => arch(x, y) && !door(x, y) && (y < springing ? (int)y % 30 == 0 : Mathf.Repeat(Mathf.Atan2(y - springing, x - 450f) * Mathf.Rad2Deg, 18f) < 1.6f), Darken(trim, 0.75f));
        front.Fill(door, wood);
        front.Fill((x, y) => door(x, y) && Mathf.Repeat(x - 450f, 22f) < 2f, darkWood);
        front.Fill((x, y) => door(x, y) && Mathf.Abs(x - 450f) < 3f, Darken(darkWood, 0.6f));
        front.Fill((x, y) => door(x, y) && (y >= ground + 50 && y < ground + 62 || y >= ground + 170 && y < ground + 182), iron);
        foreach (float ringX in new[] { 426f, 474f })
            front.Fill((x, y) => Circle(ringX, ground + 120f, 12f)(x, y) && !Circle(ringX, ground + 120f, 7f)(x, y), iron);

        // The banners, at 290 and 610: a rod, the cloth with trimmed edges and a round emblem, and a swallowtail.
        float FromBanner(float x) => Mathf.Min(Mathf.Abs(x - 290f), Mathf.Abs(x - 610f));
        front.Fill((x, y) => FromBanner(x) < 40f && y >= 780f && y < 788f, Darken(trim, 0.7f));
        Shape cloth = (x, y) => FromBanner(x) < 32f && y < 780f && y > 430f + 50f * (1f - FromBanner(x) / 32f);
        front.Fill(cloth, banner);
        front.Fill((x, y) => cloth(x, y) && (FromBanner(x) > 26f || Circle(0f, 690f, 15f)(FromBanner(x), y) && !Circle(0f, 690f, 9f)(FromBanner(x), y)), bannerTrim);
        return front.Save(name, new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // The boss finisher's slash runs between these pixels of a 480x270 canvas: stretched
    // over a 1920x1080 screen each pixel is 4x4.
    static readonly Vector2 SlashFrom = new Vector2(16f, 236f), SlashTo = new Vector2(464f, 34f), SlashCanvas = new Vector2(480f, 270f);

    // A slash across the whole screen for the boss finisher: a blade-shaped streak from the
    // top left down to the bottom right, `halfWidth` pixels each side of its middle and
    // tapering to points. Pivot in the middle.
    static Sprite DrawSlash(string name, float halfWidth, Color32 color)
    {
        Vector2 from = SlashFrom, to = SlashTo;
        Vector2 along = to - from, across = new Vector2(-along.y, along.x).normalized;
        var art = new PixelArt((int)SlashCanvas.x, (int)SlashCanvas.y);
        art.Fill((x, y) =>
        {
            var p = new Vector2(x, y) - from;
            float t = Vector2.Dot(p, along) / along.sqrMagnitude;
            return t > 0f && t < 1f && Mathf.Abs(Vector2.Dot(p, across)) < halfWidth * Mathf.Pow(Mathf.Sin(Mathf.PI * t), 0.6f);
        }, color);
        return art.Save(name, new Vector2(0.5f, 0.5f), default, UIArtFolder);
    }

    // The bits of the finisher's elements, at the slash's pixel size: three frames of a
    // flame (red, orange, a yellow core), three ice crystals (lit on the left, a white edge),
    // three bolts of lightning (yellow with a white core) and two leaves (light and dark).
    static void DrawFinisherBits(Art art)
    {
        art.flames = new Sprite[3];
        for (int frame = 0; frame < 3; frame++)
        {
            var flame = new PixelArt(12, 20);
            float sway = new[] { 0f, 1.5f, -1.3f }[frame], top = new[] { 19f, 16f, 18f }[frame];
            Shape Tongue(float halfWidth, float height) => (x, y) =>
                y < height && Mathf.Abs(x - 6f - sway * (y / height) * (y / height)) < halfWidth * Mathf.Sin(Mathf.PI * Mathf.Pow(y / height, 0.55f));
            flame.Fill(Tongue(5.6f, top), Rgb(206, 44, 26));
            flame.Fill(Tongue(3.8f, top * 0.78f), Rgb(250, 132, 34));
            flame.Fill(Tongue(2f, top * 0.5f), Rgb(255, 228, 126));
            art.flames[frame] = flame.Save($"Flame{frame}", new Vector2(0.5f, 0f), default, UIArtFolder);
        }

        art.iceShards = new Sprite[3];
        for (int variant = 0; variant < 3; variant++)
        {
            var ice = new PixelArt(10, 24);
            float lean = new[] { -1.5f, 0.5f, 2f }[variant], height = new[] { 23f, 18f, 21f }[variant];
            Shape shard = (x, y) => y < height && Mathf.Abs(x - 5f - lean * y / height) < 3.4f * (1f - y / height) + 0.4f;
            ice.Fill(shard, Rgb(206, 232, 252));
            ice.Fill((x, y) => shard(x, y) && x > 5f + lean * y / height, Rgb(120, 170, 232));
            ice.Fill((x, y) => shard(x, y) && !shard(x - 1f, y), Rgb(255, 255, 255));
            art.iceShards[variant] = ice.Save($"IceShard{variant}", new Vector2(0.5f, 0f), default, UIArtFolder);
        }

        art.bolts = new Sprite[3];
        var random = new System.Random(3);
        for (int variant = 0; variant < 3; variant++)
        {
            var bolt = new PixelArt(14, 28);
            Vector2[] points = Enumerable.Range(0, 6).Select(i => new Vector2(7f + (i % 2 == 0 ? -1f : 1f) * random.Next(1, 5), 1f + i * 5.2f)).ToArray();
            bolt.Fill(Stroke(points, 2.6f), Rgb(255, 214, 60));
            bolt.Fill(Stroke(points, 1f), Rgb(255, 255, 236));
            art.bolts[variant] = bolt.Save($"Bolt{variant}", new Vector2(0.5f, 0.5f), default, UIArtFolder);
        }

        art.leaves = new Sprite[2];
        for (int variant = 0; variant < 2; variant++)
        {
            var leaf = new PixelArt(8, 6);
            Shape blade = Ellipse(4f, 3f, 3.6f, 2.2f);
            leaf.Fill(blade, variant == 0 ? Rgb(112, 204, 92) : Rgb(64, 150, 70));
            leaf.Fill((x, y) => blade(x, y) && Mathf.Abs(y - 3f - (x - 4f) * 0.3f) < 0.5f, Rgb(40, 104, 52)); // its midrib
            art.leaves[variant] = leaf.Save($"Leaf{variant}", new Vector2(0.5f, 0.5f), default, UIArtFolder);
        }

        // The stone power's: a boulder (lit at the top left), and the ring of its shield.
        var rock = new PixelArt(16, 14);
        Shape stone = Or(Ellipse(8f, 6.5f, 7.5f, 6f), Ellipse(5f, 9f, 4f, 4f));
        rock.Fill(stone, Rgb(120, 112, 104));
        rock.Fill((x, y) => stone(x, y) && x + y > 17f, Rgb(84, 78, 74));
        rock.Fill((x, y) => stone(x, y) && x + y < 11f, Rgb(156, 148, 138));
        art.boulder = rock.Save("Boulder", new Vector2(0.5f, 0.5f), default, UIArtFolder);
        var ring = new PixelArt(32, 32);
        ring.Fill(Ring(16f, 16f, 13.5f, 15.5f), new Color32(140, 200, 130, 200));
        ring.Dither(Circle(16f, 16f, 13.5f), new Color32(140, 200, 130, 60));
        art.shieldRing = ring.Save("ShieldRing", new Vector2(0.5f, 0.5f), default, UIArtFolder);
    }

    // Sharp, steep ice peaks: a strip that tiles sideways (each peak measured around it).
    // The tallest stand at the back and are the palest, the nearer ones darker, each lit on
    // its left face. Pivot at the bottom middle.
    static Sprite DrawIcePeaks()
    {
        const int width = 600, height = 330;
        var random = new System.Random(11);
        var peaks = Enumerable.Range(0, 11).Select(i => (x: i * width / 11f + random.Next(-14, 15), top: (float)random.Next(130, 320), half: (float)random.Next(30, 52)))
            .OrderByDescending(peak => peak.top).ToArray();

        var art = new PixelArt(width, height);
        for (int i = 0; i < peaks.Length; i++)
        {
            var p = peaks[i];
            float Offset(float x) => Mathf.Repeat(x - p.x + width * 0.5f, width) - width * 0.5f;
            Shape peak = (x, y) => y < p.top * (1f - Mathf.Abs(Offset(x)) / p.half);
            float depth = i / (peaks.Length - 1f); // 0 for the tallest, at the back
            art.Fill(peak, Color32.Lerp(Rgb(206, 226, 242), Rgb(120, 150, 186), depth));
            art.Fill((x, y) => peak(x, y) && Offset(x) > 0f, Color32.Lerp(Rgb(156, 186, 216), Rgb(84, 110, 150), depth));
        }
        art.Fill((x, y) => y < 24f, Rgb(84, 110, 150)); // their feet run together
        return art.Save("IcePeaks", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // The ice arena's floor, in the ground block's 9-slice layout (see DrawLevelGround):
    // smooth, glossy ice with faint streaks in it and nothing standing up on top, so his
    // boots meet its surface.
    static Sprite DrawIceFloor()
    {
        const int tile = 96, edge = 3, cap = 24;
        const int width = edge * 2 + tile, height = edge + tile + cap;
        const int surface = height - GroundBladeRows;
        var ice = new PixelArt(width, height);

        Shape solid = (x, y) => y < surface;
        ice.Fill(solid, Rgb(70, 108, 156));
        ice.Fill((x, y) => solid(x, y) && ((int)x + (int)y) % 48 < 2 && y < surface - 14, Rgb(92, 134, 182)); // streaks (48 fits the tile twice each way)
        ice.Fill((x, y) => solid(x, y) && y >= surface - 12, Rgb(160, 200, 230));
        ice.Fill((x, y) => solid(x, y) && y >= surface - 3, Rgb(214, 236, 248));
        ice.Fill((x, y) => solid(x, y) && y >= surface - 1, Rgb(246, 252, 255));
        foreach (int x in new[] { 18, 52, 80 })
            ice.Fill(Stroke(new[] { new Vector2(x, surface - 10), new Vector2(x + 8, surface - 5) }, 1.5f), Rgb(246, 252, 255)); // glints
        ice.Fill((x, y) => solid(x, y) && (x < edge - 1 || x > width - edge + 1 || y < edge - 1), Rgb(48, 78, 120));
        return ice.Save("IceFloor", new Vector2(0.5f, 0.5f), new Vector4(edge, edge, edge, cap), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A lake of lava far off: a strip that tiles sideways, with a glowing crest along its
    // top, dark crust drifting on it and bright streaks. Pivot at the bottom middle.
    static Sprite DrawLavaSea()
    {
        const int width = 240, height = 48;
        float Wave(float x) => 40f + 2.5f * Mathf.Sin(x * 2f * Mathf.PI * 3f / width) + 1.5f * Mathf.Sin(x * 2f * Mathf.PI * 8f / width + 1f);
        var lava = new PixelArt(width, height);
        Shape molten = (x, y) => y < Wave(x);
        lava.Fill(molten, Rgb(196, 78, 34));
        lava.Fill((x, y) => molten(x, y) && y >= Wave(x) - 3f, Rgb(255, 190, 86));
        foreach ((float x, float y, float radius) in new[] { (30f, 22f, 16f), (110f, 12f, 22f), (170f, 28f, 12f), (215f, 8f, 14f) })
            lava.Fill((px, py) => molten(px, py) && Ellipse(x, y, radius, 3f)(px, py), Rgb(96, 36, 30));
        foreach ((float x, float y, float length) in new[] { (60f, 30f, 18f), (140f, 20f, 26f), (190f, 34f, 12f), (10f, 6f, 20f) })
            lava.Fill((px, py) => (int)py == (int)y && px >= x && px < x + length, Rgb(242, 132, 50));
        return lava.Save("LavaSea", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A puff of smoke for the lava arena's particles: a round cloud, its edge dithered.
    // White, so the particles tint it.
    static Sprite DrawSmokePuff()
    {
        var puff = new PixelArt(40, 40);
        puff.Dither(Circle(20f, 20f, 19f), Rgb(255, 255, 255));
        puff.Fill(Circle(20f, 20f, 15f), Rgb(255, 255, 255));
        return puff.Save("SmokePuff", new Vector2(0.5f, 0.5f));
    }

    // A soft band of haze that tiles sideways: clear at its top and bottom, `alpha` through
    // its middle. Pivot in the middle.
    static Sprite DrawHazeBand(string name, Color32 color, int alpha)
    {
        var haze = new PixelArt(4, 160);
        for (int y = 0; y < 160; y++)
        {
            var shade = new Color32(color.r, color.g, color.b, (byte)(alpha * Mathf.Sin(Mathf.PI * (y + 0.5f) / 160f)));
            for (int x = 0; x < 4; x++)
                haze.Set(x, y, shade);
        }
        return haze.Save(name, new Vector2(0.5f, 0.5f));
    }

    // The sky arena's sun: a bright disc in rings of glow that fade out, dithered between.
    // Pivot in the middle.
    static Sprite DrawSunGlow()
    {
        var sun = new PixelArt(120, 120);
        foreach ((float radius, byte alpha) in new[] { (58f, (byte)28), (44f, (byte)56), (30f, (byte)100), (18f, (byte)255) })
        {
            var glow = new Color32(255, 248, 226, alpha);
            sun.Dither(Circle(60f, 60f, radius + 3f), glow);
            sun.Fill(Circle(60f, 60f, radius), glow);
        }
        return sun.Save("Sun", new Vector2(0.5f, 0.5f));
    }

    // Faint shafts of sunlight slanting down to the right. Pivot at the top left, where the sun is.
    static Sprite DrawLightRays()
    {
        var rays = new PixelArt(260, 260);
        foreach ((float x, float halfWidth, byte alpha) in new[] { (60f, 9f, (byte)40), (110f, 15f, (byte)30), (160f, 7f, (byte)46), (210f, 12f, (byte)28) })
            rays.Fill(Box(x, 120f, halfWidth, 170f, -28f), new Color32(255, 246, 214, alpha));
        return rays.Save("LightRays", new Vector2(0f, 1f));
    }

    // ------------------------------------------------- the territories' level looks

    // A territory's look in its levels (World 1's layout for now, see BuildLevel01). Its
    // colors from the back: the sky (horizon, top), far mountains, hills, trees and shrubs
    // (which trees, leafy or bare shrubs, and caps: snow on top of them for the ice), the
    // ground (see DrawLevelGround) and what drifts in the air (lightest, darkest, and its
    // slowest and fastest velocity: falling, or rising for the lava's embers). Like the ash,
    // each layer is darker than the one behind it.
    //
    // Two extras. Stone: broken pillars and fallen columns stand along the level in these
    // colors (the forest's mossy ruins, the sky castle's marble), and farRuin tints a
    // ruined castle in the distance. Clouds: the sky's far mountains are a bank of cloud and
    // its hills heaps of cloud, with caps as their bright rims.
    class Biome
    {
        public string key;
        public Color32 skyHorizon, skyTop, mountainColor, hillColor, treeColor, shrubColor;
        public Color32? caps;
        public Trees trees;
        public bool leafy, clouds;
        public Color32? stone, stoneDark, stoneLight;
        public Color? farRuin;
        public Color32 soil, soilDark, speck, grassShade, grass, grassTips;
        public Color32 airLight, airDark;
        public Vector2 airSlowest, airFastest;
        public Sprite sky, mountains, hillBig, hillSmall, tree, shrub, ground, pillar, pillarStump, fallenColumn;
    }

    // In MapWorlds order; the ash (World 1) is the levels' own look.
    static readonly Biome[] Biomes =
    {
        null,
        new Biome
        {
            key = "Forest", // a jungle grown over old ruins
            skyHorizon = Rgb(108, 122, 94), skyTop = Rgb(24, 36, 32), mountainColor = Rgb(64, 84, 70),
            hillColor = Rgb(36, 58, 44), treeColor = Rgb(26, 44, 34), shrubColor = Rgb(44, 70, 46), trees = Trees.Jungle, leafy = true,
            stone = Rgb(96, 108, 92), stoneDark = Rgb(72, 84, 70), stoneLight = Rgb(116, 126, 106), farRuin = new Color(0.8f, 1f, 0.84f), // mossy
            soil = Rgb(54, 44, 36), soilDark = Rgb(36, 30, 26), speck = Rgb(70, 58, 46), grassShade = Rgb(34, 60, 36), grass = Rgb(60, 96, 50), grassTips = Rgb(104, 138, 66),
            airLight = Rgb(150, 170, 80), airDark = Rgb(96, 110, 50), airSlowest = new Vector2(0.1f, -0.4f), airFastest = new Vector2(0.45f, -0.2f), // leaves
        },
        new Biome
        {
            key = "Ice",
            skyHorizon = Rgb(156, 166, 182), skyTop = Rgb(48, 56, 74), mountainColor = Rgb(116, 126, 146), caps = Rgb(222, 230, 240),
            hillColor = Rgb(88, 98, 118), treeColor = Rgb(66, 76, 96), shrubColor = Rgb(104, 116, 136), trees = Trees.Pine, leafy = true,
            soil = Rgb(74, 82, 102), soilDark = Rgb(50, 56, 74), speck = Rgb(92, 102, 124), grassShade = Rgb(176, 188, 206), grass = Rgb(214, 222, 234), grassTips = Rgb(240, 244, 250),
            airLight = Rgb(242, 246, 252), airDark = Rgb(200, 210, 226), airSlowest = new Vector2(-0.05f, -0.5f), airFastest = new Vector2(0.2f, -0.3f), // snow
        },
        new Biome
        {
            key = "Air", // the air castle's grounds, above the clouds
            skyHorizon = Rgb(176, 192, 210), skyTop = Rgb(62, 84, 122), mountainColor = Rgb(200, 210, 224), caps = Rgb(238, 242, 248),
            hillColor = Rgb(214, 222, 234), shrubColor = Rgb(190, 202, 218), trees = Trees.None, leafy = true, clouds = true,
            stone = Rgb(206, 212, 222), stoneDark = Rgb(170, 180, 198), stoneLight = Rgb(228, 232, 240), // marble
            soil = Rgb(112, 122, 138), soilDark = Rgb(84, 92, 110), speck = Rgb(138, 148, 162), grassShade = Rgb(84, 118, 102), grass = Rgb(118, 156, 122), grassTips = Rgb(176, 206, 160),
            airLight = Rgb(244, 247, 252), airDark = Rgb(206, 216, 232), airSlowest = new Vector2(0.8f, -0.5f), airFastest = new Vector2(1.6f, -0.3f), // wisps on the wind
        },
        new Biome
        {
            key = "Lava",
            skyHorizon = Rgb(128, 56, 40), skyTop = Rgb(34, 22, 26), mountainColor = Rgb(70, 38, 38),
            hillColor = Rgb(46, 30, 32), treeColor = Rgb(36, 24, 26), shrubColor = Rgb(40, 26, 28),
            soil = Rgb(42, 32, 34), soilDark = Rgb(26, 20, 22), speck = Rgb(170, 70, 36), grassShade = Rgb(30, 22, 24), grass = Rgb(58, 40, 38), grassTips = Rgb(196, 92, 46),
            airLight = Rgb(250, 170, 80), airDark = Rgb(210, 90, 40), airSlowest = new Vector2(-0.1f, 0.25f), airFastest = new Vector2(0.2f, 0.55f), // rising embers
        },
    };

    static void DrawBiomeArt()
    {
        foreach (Biome biome in Biomes.Where(biome => biome != null))
        {
            biome.sky = DrawSkyGradient(biome.key + "Sky", biome.skyHorizon, biome.skyTop);
            biome.mountains = DrawMountains(biome.key + "Mountains", biome.mountainColor, biome.caps, biome.clouds);
            biome.hillBig = DrawLevelHill(biome.key + "HillBig", 480, 216, 60, new[] { 0.34f, 0.5f, 0.64f }, biome.hillColor, biome.trees, biome.caps, biome.clouds);
            biome.hillSmall = DrawLevelHill(biome.key + "HillSmall", 288, 138, 40, new[] { 0.55f }, biome.hillColor, biome.trees, biome.caps, biome.clouds);
            if (biome.trees != Trees.None)
                biome.tree = DrawLevelTree(biome.key + "Tree", biome.treeColor, biome.trees, biome.caps);
            if (biome.stone.HasValue)
            {
                biome.pillar = DrawBrokenPillar(biome.key + "Pillar", 360, biome.stone.Value, biome.stoneDark.Value, biome.stoneLight.Value);
                biome.pillarStump = DrawBrokenPillar(biome.key + "PillarStump", 110, biome.stone.Value, biome.stoneDark.Value, biome.stoneLight.Value);
                biome.fallenColumn = DrawFallenColumn(biome.key + "FallenColumn", biome.stone.Value, biome.stoneDark.Value);
            }
            biome.shrub = DrawBush(biome.key + "Shrub", biome.shrubColor, biome.leafy, biome.caps);
            biome.ground = DrawLevelGround(biome.key + "Ground", biome.soil, biome.soilDark, biome.speck, biome.grassShade, biome.grass, biome.grassTips);
        }
    }

    // A smooth sky from the horizon color (bottom) up to the top color. Tiled sideways.
    static Sprite DrawSkyGradient(string name, Color32 horizon, Color32 top)
    {
        var sky = new PixelArt(4, 160);
        for (int y = 0; y < 160; y++)
            for (int x = 0; x < 4; x++)
                sky.Set(x, y, Color32.Lerp(horizon, top, y / 159f));
        return sky.Save(name, new Vector2(0.5f, 0f));
    }

    // ---------------------------------------------- world 0 art: the fallen castle

    // The castle's floor: worn flagstones over its foundations, with grit and stone chips
    // standing above the walking surface where the grass is outside (they cover his soles
    // the same way). The ground's 9-slice layout, so it lines up with a ground block.
    // Colors: the foundation blocks, the joints between stones, the flagstones' worn top,
    // the tile's dark edges, and the chips of stone lying on it.
    static Sprite DrawCastleFloor(string name, Color32 block, Color32 joint, Color32 top, Color32 edges, Color32 chip)
    {
        const int tile = 96, edge = 3, cap = 24;
        const int width = edge * 2 + tile, height = edge + tile + cap;
        const int surface = height - GroundBladeRows;
        var floor = new PixelArt(width, height);

        // Foundation blocks 48 x 24, offset half a block on alternate courses, so they fit the tile.
        Shape solid = (x, y) => y < surface;
        floor.Fill(solid, block);
        floor.Fill((x, y) => solid(x, y) && y < surface - 10 &&
                             ((int)y % 24 == 0 || ((int)x + (int)y / 24 % 2 * 24) % 48 == 0), joint);
        // The flagstones: a lighter worn top, cut every 32 pixels.
        floor.Fill((x, y) => solid(x, y) && y >= surface - 10, top);
        floor.Fill((x, y) => solid(x, y) && y >= surface - 10 && y < surface - 7, joint);
        floor.Fill((x, y) => solid(x, y) && y >= surface - 10 && (int)x % 32 == 0, joint);
        floor.Fill((x, y) => solid(x, y) && (x < edge || x > width - edge || y < edge), edges);

        // Grit and chips of stone lying on the flagstones, kept clear of the tile's edges.
        var random = new System.Random(9);
        for (int x = edge + 4; x < edge + tile - 6; x += random.Next(5, 12))
        {
            int left = x, chipWidth = random.Next(2, 5), chipHeight = random.Next(1, 4);
            floor.Fill((px, py) => px >= left && px < left + chipWidth && py >= surface && py < surface + chipHeight, random.Next(2) == 0 ? chip : joint);
        }
        return floor.Save(name, new Vector2(0.5f, 0.5f), new Vector4(edge, edge, edge, cap), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // The castle's broken outer wall, with the great arched gateway he walks through: the
    // battlements half gone, the right side collapsed, and the portcullis torn off except
    // for a few teeth. Pivot at the bottom middle.
    static Sprite DrawGateRuin()
    {
        const int width = 900, height = 660;
        float Jag(float x) => 6f * Mathf.Sin(x * 0.37f) + 5f * Mathf.Sin(x * 0.11f + 1f);
        float Top(float x) => x < 640f ? 600f + Jag(x) : 600f - (x - 640f) * 1.5f + Jag(x) * 2f;
        Shape merlons = (x, y) => x > 30f && x < 330f && y >= 600f && y < 640f && (int)(x - 30f) % 44 < 24;
        Shape arch = Or((x, y) => Mathf.Abs(x - 450f) < 150f && y < 300f, Circle(450f, 300f, 150f));
        Shape wall = (x, y) => x > 20f && x < 880f && (y < Top(x) || merlons(x, y)) && !arch(x, y);

        var gate = new PixelArt(width, height);
        gate.Fill(wall, Palette['8']);
        gate.Fill((x, y) => wall(x, y) && (int)y % 30 == 0, Palette['%']); // courses of stone
        gate.Fill((x, y) => arch(x, y) && y > 390f && (int)x % 26 < 4, Palette['%']); // portcullis teeth
        foreach ((float x, float y) in new[] { (110f, 400f), (790f, 220f), (230f, 230f) })
            gate.Fill(Or((px, py) => Mathf.Abs(px - x) < 6f && py > y - 30f && py < y + 10f, Ellipse(x, y + 10f, 6f, 6f)), Palette['%']); // arrow slits
        return gate.Save("GateRuin", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // The back wall inside the castle, a strip that tiles along the hall. The roof is gone:
    // its top is broken into steps of masonry, and its tall windows are empty, so the sky
    // shows through. Every wave fits the strip a whole number of times, so the ends join up.
    static Sprite DrawCastleWall()
    {
        const int width = 600, height = 620;
        float Wave(float x, float count, float phase) => Mathf.Sin(x * 2f * Mathf.PI * count / width + phase);
        float Top(float x) => Mathf.Round((520f + 40f * Wave(x, 2f, 0f) + 24f * Wave(x, 5f, 1f) + 10f * Wave(x, 13f, 2f)) / 12f) * 12f;
        Shape arched = Or((x, y) => Mathf.Abs(x - 150f) < 22f && y > 200f && y < 380f, Circle(150f, 380f, 22f));
        Shape window = (x, y) => arched(Mathf.Repeat(x, 300f), y); // two per strip
        Shape wall = (x, y) => y < Top(x) && !window(x, y);

        var hall = new PixelArt(width, height);
        hall.Fill(wall, Palette['8']);
        hall.Fill((x, y) => wall(x, y) && (int)y % 32 == 0, Palette['%']); // courses of stone
        return hall.Save("CastleWall", new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A fluted stone pillar on a plinth, broken off at the top. Pivot at the bottom middle.
    static Sprite DrawBrokenPillar(string name, int shaftHeight, Color32 stone, Color32 flutes, Color32 plinth)
    {
        var pillar = new PixelArt(70, shaftHeight + 50);
        float Break(float x) => shaftHeight + (x - 15f) * 0.8f + 5f * Mathf.Sin(x * 0.9f); // jagged, sloping break
        Shape shaft = (x, y) => x > 15f && x < 55f && y < Break(x);
        pillar.Fill(shaft, stone);
        pillar.Fill((x, y) => shaft(x, y) && (int)(x - 15f) % 10 == 0, flutes);
        pillar.Fill((x, y) => x > 8f && x < 62f && y < 20f, plinth);
        return pillar.Save(name, new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A pillar that fell: one long drum lying on the floor, broken at the right end.
    static Sprite DrawFallenColumn(string name, Color32 stone, Color32 flutes)
    {
        var column = new PixelArt(250, 48);
        Shape drum = (x, y) => x > 6f && x < 236f + 5f * Mathf.Sin(y * 0.7f) && y < 42f;
        column.Fill(drum, stone);
        column.Fill((x, y) => drum(x, y) && (int)y % 10 == 4, flutes); // lying sideways
        return column.Save(name, new Vector2(0.5f, 0f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A long tapestry hanging from a rod on the hall's wall, torn, holed and scorched along
    // the bottom. Pivot at the middle of the rod.
    static Sprite DrawTapestry()
    {
        var tapestry = new PixelArt(64, 232);
        tapestry.Fill((x, y) => x > 2f && x < 62f && y > 224f && y < 229f, Palette['x']); // rod
        Shape cloth = (x, y) => x > 10f && x < 54f && y < 225f && y > 30f + 18f * Mathf.Abs(Mathf.Sin(x * 0.3f)) + (x - 10f) * 0.6f
                                && !Ellipse(24f, 150f, 3f, 5f)(x, y) && !Ellipse(40f, 92f, 4f, 3f)(x, y);
        tapestry.Fill(cloth, Palette['>']);
        tapestry.Fill((x, y) => cloth(x, y) && (!cloth(x, y - 6f) || (int)x % 11 == 0), Palette['t']); // scorched hem, folds
        return tapestry.Save("Tapestry", new Vector2(0.5f, 1f), pixelsPerUnit: LevelPixelsPerUnit);
    }

    // A round world spot. Light gray so the map can tint it blue (open) or red (locked).
    static Sprite DrawNodeBody()
    {
        var node = new PixelArt(16, 16);
        node.Fill(Circle(8f, 8f, 6.5f), Palette['S']);
        return node.Save("NodeBody", new Vector2(0.5f, 0.5f));
    }

    // The ring around a world spot while it's highlighted.
    static Sprite DrawNodeRing()
    {
        var ring = new PixelArt(26, 26);
        ring.Fill(Ring(13f, 13f, 9f, 11f), Palette['L']);
        return ring.Save("NodeRing", new Vector2(0.5f, 0.5f));
    }

    // The blue halo that makes open worlds light up.
    static Sprite DrawNodeGlow()
    {
        var glow = new PixelArt(26, 26);
        glow.Fill(Ring(13f, 13f, 7.5f, 10f), Palette['w']); // WorldNode tints it its spot's open color
        return glow.Save("NodeGlow", new Vector2(0.5f, 0.5f));
    }

    static Shape Ring(float centerX, float centerY, float inner, float outer) => (x, y) =>
    {
        float distance = Vector2.Distance(new Vector2(x, y), new Vector2(centerX, centerY));
        return distance > inner && distance < outer;
    };

    // A dithered shadow: every other pixel, the classic retro see-through trick.
    static Sprite DrawShadow()
    {
        var shadow = new PixelArt(16, 6);
        shadow.Dither(Ellipse(8f, 3f, 7f, 2.5f), Palette['k']);
        return shadow.Save("Shadow", new Vector2(0.5f, 0.5f));
    }

    // ----------------------------------------------------------------- island map
    //
    // The world map is one island split into five regions: a green center with a keep,
    // jungle forest to the west, snow to the north, the sky fields to the east and lava to the south,
    // each with its landmark out near the coast, all ringed by ocean. The island is twice
    // the screen's size each way, so the camera follows the player around it.
    //
    // Everything below is laid out on a 480x270 grid (one screen; layout units are 1/50
    // of that) and then drawn MapScale times bigger. The ground is one picture centered
    // on (0, 0); trees, rocks and castles are separate sprites on top, so they
    // depth-sort with the player and can block him.

    enum Region { Center, Forest, Snow, Air, Lava }

    const int MapScale = 2;
    const int MapWidth = 480 * MapScale; // map pixels, 50 per unit
    const int MapHeight = 270 * MapScale;
    static readonly Vector2 IslandCenter = new Vector2(240f, 135f) * MapScale;
    static readonly Vector2 IslandRadius = new Vector2(200f, 110f) * MapScale;
    static readonly Vector2 MapPlayerStart = new Vector2(0.7f, -0.4f) * MapScale;

    // One entry per world, in WorldMapData order: its region and where its landmark stands
    // (the base, in layout units). The keep is in the middle; the rest are near the coast.
    static readonly (Region region, Vector2 landmark)[] MapWorlds =
    {
        (Region.Center, new Vector2(0f, 0.13f)),
        (Region.Forest, new Vector2(-3.25f, 0.15f)),
        (Region.Snow, new Vector2(0.6f, 1.65f)),
        (Region.Air, new Vector2(3.55f, 0.15f)),
        (Region.Lava, new Vector2(0.16f, -1.8f)),
    };

    static Vector2 LandmarkPosition(int world) => MapWorlds[world].landmark * MapScale;
    static Vector2 NodePosition(int world) => LandmarkPosition(world) + new Vector2(0f, -0.26f); // just in front

    // Two optional touches: rocky cliffs under the southern shores give the island a raised,
    // three-quarter look, and dotted trails lead from the center out to each world.
    static readonly bool IslandCliffs = true;
    static readonly bool WorldTrails = true;

    // Each territory's trail from the keep's spot to its castle's (layout units): bends
    // before its second level's spot, that spot (toward the middle of its area), and bends
    // after it. Its first level's spot is where the trail leaves the ash (AshBorder).
    static readonly (int world, Vector2[] before, Vector2 middle, Vector2[] after)[] Trails =
    {
        (1, new Vector2[0], new Vector2(-2.38f, 0.21f), new Vector2[0]),                       // forest
        (2, new[] { new Vector2(0.55f, 0.2f) }, new Vector2(0.06f, 1.37f), new Vector2[0]),     // snow, round the keep
        (3, new Vector2[0], new Vector2(2.42f, 0.15f), new Vector2[0]),                        // air
        (4, new Vector2[0], new Vector2(-0.8f, -1.3f), new[] { new Vector2(-0.75f, -1.95f) }), // lava, round its castle
    };

    static Vector2[] TrailPoints((int world, Vector2[] before, Vector2 middle, Vector2[] after) trail) =>
        new[] { NodePosition(0) }.Concat(trail.before.Select(point => point * MapScale)).Append(trail.middle * MapScale)
            .Concat(trail.after.Select(point => point * MapScale)).Append(NodePosition(trail.world)).ToArray();

    static Vector2[] TrailPixels((int world, Vector2[] before, Vector2 middle, Vector2[] after) trail) => TrailPoints(trail).Select(WorldToMap).ToArray();

    // Where a territory's trail leaves the ash, a little way into the territory, in world units.
    static Vector2 AshBorder(int world)
    {
        Vector2[] points = TrailPoints(Trails.First(trail => trail.world == world));
        for (int i = 0; i < points.Length - 1; i++)
        {
            for (float t = 0f; t < 1f; t += 0.01f)
            {
                Vector2 point = Vector2.Lerp(points[i], points[i + 1], t), pixel = WorldToMap(point);
                if (RegionAt(pixel.x, pixel.y) != Region.Center)
                    return point + (points[i + 1] - points[i]).normalized * 0.15f;
            }
        }
        return points[1];
    }

    // The map's levels, in WorldMapData order: World 1 at the keep, then for each other
    // territory two levels on small yellow spots (the first where its trail leaves the ash,
    // the second toward the middle of its area) and its castle, the boss. Each needs the one
    // before it in its territory cleared. All but World 1 are copies of it for now (placeholders).
    static readonly string[] Territories = { "Ash", "Forest", "Ice", "Air", "Lava" }; // in MapWorlds order

    // What each level is called on the map and in its opening: each territory's two levels,
    // then its boss (the ash has only World 1).
    static readonly string[][] LevelNames =
    {
        new[] { "Burnt in Ashes" },
        new[] { "Leaf Me Alone", "Ruined It", "Root of All Evil" },
        new[] { "Cold Feet", "Brain Freeze", "Absolute Zero" },
        new[] { "Out of Thin Air", "Winging It", "Castle in the Air" },
        new[] { "Low Heat", "Medium Rare", "Well Done" },
    };

    static IEnumerable<(string name, string scene, int territory, int level)> MapLevels()
    {
        yield return (LevelNames[0][0], SceneNames.Level01, 0, 2); // on the keep's (castle) spot
        for (int territory = 1; territory < Territories.Length; territory++)
        {
            for (int level = 0; level < 3; level++)
                yield return (LevelNames[territory][level], Territories[territory] + (level < 2 ? $"Sub{level + 1}" : "Boss"), territory, level);
        }
    }

    // 0 and 1: the yellow spots. 2: the castle's.
    static Vector2 LevelSpot(int territory, int level) =>
        level == 2 ? NodePosition(territory)
        : level == 0 ? AshBorder(territory)
        : Trails.First(trail => trail.world == territory).middle * MapScale;

    static IEnumerable<string> PlaceholderLevels => MapLevels().Select(level => level.scene).Where(scene => scene != SceneNames.Level01);

    // Water and lava, in layout pixels (see Scaled).
    static readonly Vector2[] River =
    {
        new Vector2(178, 199), new Vector2(170, 186), new Vector2(176, 172), new Vector2(162, 158), new Vector2(166, 142),
        new Vector2(150, 126), new Vector2(136, 110), new Vector2(118, 100), new Vector2(98, 96), new Vector2(78, 100), new Vector2(56, 106),
    };
    static readonly Vector2[][] LavaCracks = // spreading from the lava castle
    {
        new[] { new Vector2(240, 44), new Vector2(226, 34), new Vector2(214, 20), new Vector2(202, 8) },
        new[] { new Vector2(256, 44), new Vector2(272, 34), new Vector2(292, 28), new Vector2(306, 14) },
        new[] { new Vector2(248, 40), new Vector2(244, 24), new Vector2(252, 10) },
        new[] { new Vector2(232, 52), new Vector2(210, 60), new Vector2(190, 56), new Vector2(170, 42) },
        new[] { new Vector2(264, 54), new Vector2(290, 62), new Vector2(318, 58), new Vector2(336, 44) },
    };
    static readonly Shape FrozenLake = Or(
        Ellipse(185f * MapScale, 208f * MapScale, 18f * MapScale, 9f * MapScale),
        Ellipse(208f * MapScale, 222f * MapScale, 7f * MapScale, 4f * MapScale));

    static Vector2[] Scaled(Vector2[] layoutPoints) => layoutPoints.Select(point => point * MapScale).ToArray();
    static Vector2 WorldToMap(Vector2 position) => position * RetroPixelsPerUnit + IslandCenter;
    static Vector2 MapToWorld(float x, float y) => (new Vector2(x, y) - IslandCenter) / RetroPixelsPerUnit;

    // A map pixel in island coordinates: (0, 0) at the center, distance 1 on the base ellipse.
    static Vector2 IslandOffset(float x, float y) =>
        new Vector2((x - IslandCenter.x) / IslandRadius.x, (y - IslandCenter.y) / IslandRadius.y);

    // How far out the coast is in each direction (1 = the base ellipse). A few waves make it irregular.
    static float CoastRadius(float angle) =>
        1f + 0.035f * Mathf.Sin(angle * 5f + 0.7f) + 0.025f * Mathf.Sin(angle * 9f + 2.1f) + 0.015f * Mathf.Sin(angle * 17f);

    static bool OnIsland(float x, float y, float margin = 0f)
    {
        Vector2 p = IslandOffset(x, y);
        return p.magnitude <= CoastRadius(Mathf.Atan2(p.y, p.x)) - margin;
    }

    static Region RegionAt(float x, float y)
    {
        Vector2 p = IslandOffset(x, y);

        // A wobbly oval in the middle...
        float wobble = 0.12f * Mathf.Sin(x / MapScale * 0.09f) + 0.1f * Mathf.Sin(y / MapScale * 0.13f + 1.3f);
        if (Mathf.Pow(p.x / 0.3f, 2) + Mathf.Pow(p.y / 0.38f, 2) <= 1f + wobble)
            return Region.Center;

        // ...and four slices around it, with wavy borders.
        float angle = Mathf.Atan2(p.y, p.x) * Mathf.Rad2Deg + 9f * Mathf.Sin(p.magnitude * 9f);
        angle = (angle + 360f) % 360f;
        if (angle >= 50f && angle < 130f)
            return Region.Snow;
        if (angle >= 130f && angle < 215f)
            return Region.Forest;
        if (angle >= 215f && angle < 325f)
            return Region.Lava;
        return Region.Air;
    }

    // A rectangle centered on (centerX, centerY), turned by `degrees`.
    static Shape Box(float centerX, float centerY, float halfWidth, float halfHeight, float degrees)
    {
        float cos = Mathf.Cos(degrees * Mathf.Deg2Rad), sin = Mathf.Sin(degrees * Mathf.Deg2Rad);
        return (x, y) => Mathf.Abs((x - centerX) * cos + (y - centerY) * sin) <= halfWidth &&
                         Mathf.Abs((y - centerY) * cos - (x - centerX) * sin) <= halfHeight;
    }

    static Shape Ellipse(float centerX, float centerY, float radiusX, float radiusY) =>
        (x, y) => Mathf.Pow((x - centerX) / radiusX, 2) + Mathf.Pow((y - centerY) / radiusY, 2) <= 1f;

    // Everything within width/2 of a line through the points.
    static Shape Stroke(Vector2[] points, float width)
    {
        return (x, y) =>
        {
            var p = new Vector2(x, y);
            for (int i = 0; i < points.Length - 1; i++)
            {
                Vector2 a = points[i], b = points[i + 1];
                float t = Mathf.Clamp01(Vector2.Dot(p - a, b - a) / (b - a).sqrMagnitude);
                if (Vector2.Distance(p, a + t * (b - a)) <= width * 0.5f)
                    return true;
            }
            return false;
        };
    }

    // The map's colors: muted and flat like the levels, with no outlines. The center was
    // burnt to ash in the war; the other regions keep their elements.
    static readonly Color32[] MapGround =
    {
        Rgb(92, 86, 82),    // center: ash
        Rgb(50, 78, 56),    // forest: jungle
        Rgb(190, 194, 200), // snow
        Rgb(132, 158, 150), // air: the sky fields
        Rgb(94, 52, 50),    // lava
    };
    static readonly Color32 MapScorch = Rgb(72, 67, 65); // burnt patches in the ash
    static readonly Color32 MapOcean = Rgb(42, 54, 68), MapWave = Rgb(52, 66, 82), MapSurf = Rgb(84, 98, 112);

    static Color32 Darken(Color32 color, float factor) => new Color32((byte)(color.r * factor), (byte)(color.g * factor), (byte)(color.b * factor), 255);

    class MapArt
    {
        public Sprite island, ocean, jungleTree, ruinStone, snowPine, deadTree, boulder, spire, floatRock, cloud, islet;
        public Sprite[] landmarks; // one per world, in MapWorlds order
    }

    static MapArt DrawMapArt()
    {
        var ocean = new PixelArt(16, 16);
        ocean.Fill((x, y) => true, MapOcean);
        ocean.Fill((x, y) => (int)y == 12 && x > 3f && x < 7f || (int)y == 4 && x > 10f && x < 14f, MapWave);

        return new MapArt
        {
            island = DrawIsland(),
            ocean = ocean.Save("Ocean", new Vector2(0.5f, 0.5f)),
            jungleTree = DrawJungleTree(),
            ruinStone = DrawRuinStone(),
            floatRock = DrawFloatRock(),
            cloud = DrawMapCloud(),
            snowPine = DrawPine("SnowPine", Rgb(214, 218, 224), Rgb(70, 88, 92)),
            deadTree = DrawDeadTree(),
            boulder = DrawBoulder(),
            spire = DrawSpire(),
            islet = DrawIslet(),
            landmarks = new[]
            {
                // World 1's keep, burnt and broken: every block's top knocked jagged ('x').
                DrawFortress("Keep", 32, 34, Rgb(74, 70, 72), Rgb(56, 52, 56), Rgb(56, 52, 56), Rgb(30, 28, 32), Rgb(30, 28, 32),
                    (9, 23, 20, 'x'), (13, 19, 25, 'x'), (1, 8, 17, 'x'), (24, 31, 13, 'x'), (4, 28, 11, 'x')),
                DrawJungleRuin(),
                DrawFortress("IceCastle", 40, 46, Rgb(176, 196, 214), Rgb(136, 158, 182), Rgb(112, 136, 164), Rgb(52, 60, 72), Rgb(52, 60, 72),
                    (12, 28, 26, 'b'), (16, 24, 34, 'r'), (2, 10, 22, 'r'), (30, 38, 22, 'r'), (5, 35, 14, 'b')),
                DrawSkyCastle(),
                DrawFortress("LavaCastle", 44, 44, Rgb(62, 52, 60), Rgb(46, 38, 46), Rgb(36, 30, 36), Rgb(214, 120, 64), Rgb(214, 120, 64),
                    (14, 30, 26, 'b'), (18, 26, 33, 'r'), (3, 11, 22, 'r'), (33, 41, 22, 'r'), (6, 38, 14, 'b')),
            },
        };
    }

    // The island's ground: each region's flat color (burnt patches across the ashen
    // center), then water, lava, the trails, the cliffs and the surf.
    static Sprite DrawIsland()
    {
        bool Scorched(float x, float y) => Mathf.Sin(x * 0.071f) + Mathf.Sin(y * 0.093f + 1f) + Mathf.Sin((x + y) * 0.047f) > 1.4f;

        var map = new PixelArt(MapWidth, MapHeight);
        var land = new bool[MapWidth, MapHeight];
        for (int y = 0; y < MapHeight; y++)
        {
            for (int x = 0; x < MapWidth; x++)
            {
                if (!OnIsland(x + 0.5f, y + 0.5f))
                    continue;

                land[x, y] = true;
                Region region = RegionAt(x + 0.5f, y + 0.5f);
                map.Set(x, y, region == Region.Center && Scorched(x, y) ? MapScorch : MapGround[(int)region]);
            }
        }

        Shape In(Region region) => (x, y) => OnIsland(x, y) && RegionAt(x, y) == region;

        // Frozen lake and a river running from it to the sea.
        Shape inSnow = In(Region.Snow);
        map.Fill((x, y) => FrozenLake(x, y) && inSnow(x, y), Rgb(150, 168, 184));
        Shape river = Stroke(Scaled(River), 5f);
        map.Fill((x, y) => river(x, y) && OnIsland(x, y), Rgb(78, 100, 122));

        // Lava cracks, still glowing.
        Shape inLava = In(Region.Lava);
        foreach (Vector2[] crack in LavaCracks.Select(Scaled))
        {
            Shape bright = Stroke(crack, 3f), core = Stroke(crack, 1.2f);
            map.Fill((x, y) => bright(x, y) && inLava(x, y), Rgb(176, 84, 52));
            map.Fill((x, y) => core(x, y) && inLava(x, y), Rgb(222, 140, 76));
        }

        if (WorldTrails)
        {
            // A 2x2 dot every 7 pixels.
            foreach (var trail in Trails)
            {
                Vector2[] points = TrailPixels(trail);
                for (int i = 0; i < points.Length - 1; i++)
                {
                    float length = Vector2.Distance(points[i], points[i + 1]);
                    for (float d = 0f; d < length; d += 7f)
                    {
                        Vector2 dot = Vector2.Lerp(points[i], points[i + 1], d / length);
                        int dx = Mathf.RoundToInt(dot.x), dy = Mathf.RoundToInt(dot.y);
                        foreach ((int px, int py) in new[] { (dx - 1, dy), (dx, dy), (dx - 1, dy + 1), (dx, dy + 1) })
                            map.Set(px, py, Rgb(156, 150, 142));
                    }
                }
            }
        }

        // Cliffs: a band of rock just under every south-facing stretch of shore, a darker
        // shade of the ground above it.
        var solid = (bool[,])land.Clone();
        if (IslandCliffs)
        {
            const int cliffHeight = 7;
            for (int y = 0; y < MapHeight; y++)
            {
                for (int x = 0; x < MapWidth; x++)
                {
                    if (land[x, y])
                        continue;

                    for (int depth = 1; depth <= cliffHeight; depth++) // how far below the land edge
                    {
                        if (y + depth >= MapHeight || !land[x, y + depth])
                            continue;

                        Color32 ground = MapGround[(int)RegionAt(x + 0.5f, y + depth + 0.5f)];
                        bool dark = depth >= cliffHeight - 1 || (depth > 1 && x % 5 == 0); // darker base, cracks
                        map.Set(x, y, Darken(ground, dark ? 0.5f : 0.7f));
                        solid[x, y] = true;
                        break;
                    }
                }
            }
        }

        // Surf: a light line in the water right along the shore.
        for (int y = 0; y < MapHeight; y++)
        {
            for (int x = 0; x < MapWidth; x++)
            {
                if (solid[x, y])
                    continue;

                bool nearShore = false;
                for (int dy = -2; dy <= 2 && !nearShore; dy++)
                    for (int dx = -2; dx <= 2 && !nearShore; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        nearShore = nx >= 0 && ny >= 0 && nx < MapWidth && ny < MapHeight && solid[nx, ny] && dx * dx + dy * dy <= 4;
                    }
                if (nearShore)
                    map.Set(x, y, MapSurf);
            }
        }

        return map.Save("Island", new Vector2(0.5f, 0.5f));
    }

    // A pine: three tiers on a short trunk, lit on the left.
    static Sprite DrawPine(string name, Color32 light, Color32 dark)
    {
        var pine = new PixelArt(11, 14);
        Shape Tier(float bottom, float halfWidth, float height) =>
            (x, y) => y >= bottom && y < bottom + height && Mathf.Abs(x - 5.5f) < halfWidth * (1f - (y - bottom) / height);
        Shape tree = Or(Tier(3f, 5.5f, 5f), Tier(6f, 4.5f, 4.5f), Tier(9f, 3.5f, 5f));
        pine.Fill((x, y) => Mathf.Abs(x - 5.5f) < 1f && y < 4f, Rgb(58, 48, 44)); // trunk
        pine.Fill(tree, dark);
        pine.Fill((x, y) => tree(x, y) && x < 5.5f, light);
        return pine.Save(name, new Vector2(0.5f, 0f));
    }

    // A dead, burnt tree: a bare trunk and three branches.
    static Sprite DrawDeadTree()
    {
        var tree = new PixelArt(12, 14);
        tree.Fill(Or(Stroke(new[] { new Vector2(6, 0), new Vector2(6, 11) }, 2f),
                     Stroke(new[] { new Vector2(6, 6), new Vector2(2, 10) }, 1.2f),
                     Stroke(new[] { new Vector2(6, 8), new Vector2(10, 12) }, 1.2f),
                     Stroke(new[] { new Vector2(6, 10), new Vector2(4, 13) }, 1.2f)), Rgb(52, 45, 44));
        return tree.Save("DeadTree", new Vector2(0.5f, 0f));
    }

    static Sprite DrawBoulder()
    {
        var boulder = new PixelArt(12, 10);
        Shape stone = (x, y) => y > 1f && Ellipse(6f, 4.5f, 5f, 4f)(x, y);
        boulder.Fill(stone, Rgb(132, 128, 126));
        boulder.Fill((x, y) => stone(x, y) && y < 4.5f, Rgb(96, 92, 94));
        return boulder.Save("Boulder", new Vector2(0.5f, 0f));
    }

    // A jagged rock spire for the lava fields.
    static Sprite DrawSpire()
    {
        var spire = new PixelArt(12, 20);
        Shape rock = (x, y) => y > 1f && Mathf.Abs(x - 6f) < 5f - y * 0.22f;
        spire.Fill(rock, Rgb(52, 44, 50));
        spire.Fill((x, y) => rock(x, y) && x < 6f, Rgb(70, 60, 66));
        return spire.Save("Spire", new Vector2(0.5f, 0f));
    }

    // A rock sticking out of the sea, with surf around it.
    static Sprite DrawIslet()
    {
        var islet = new PixelArt(16, 14);
        Shape stone = (x, y) => y > 3f && Ellipse(8f, 6f, 4.5f, 5f)(x, y);
        islet.Fill((x, y) => Ellipse(8f, 3.5f, 7.5f, 3f)(x, y) && !Ellipse(8f, 3.5f, 5f, 1.5f)(x, y) && y < 5f, MapSurf);
        islet.Fill(stone, Rgb(110, 106, 106));
        islet.Fill((x, y) => stone(x, y) && y < 6f, Rgb(80, 76, 78));
        return islet.Save("Islet", new Vector2(0.5f, 0.5f));
    }

    // A jungle tree: a thin trunk under a broad canopy, lit on the left and on top.
    static Sprite DrawJungleTree()
    {
        var tree = new PixelArt(13, 14);
        Shape canopy = Or(Ellipse(6.5f, 9.5f, 6f, 3.6f), Ellipse(4f, 7.5f, 3.2f, 2.2f), Ellipse(9.5f, 7.8f, 3f, 2f));
        tree.Fill((x, y) => Mathf.Abs(x - 6.5f) < 1f && y < 7f, Rgb(58, 48, 44)); // trunk
        tree.Fill(canopy, Rgb(46, 76, 56));
        tree.Fill((x, y) => canopy(x, y) && (x < 6f || y > 11f), Rgb(74, 110, 70));
        return tree.Save("JungleTree", new Vector2(0.5f, 0f));
    }

    // A broken pillar left standing in the jungle, moss on its break.
    static Sprite DrawRuinStone()
    {
        var ruin = new PixelArt(10, 13);
        Shape shaft = (x, y) => x > 2f && x < 8f && y > 1f && y < 8f + (x - 2f) * 0.7f; // broken off at a slope
        ruin.Fill((x, y) => x > 1f && x < 9f && y > 0f && y < 3f, Rgb(126, 130, 118)); // plinth
        ruin.Fill(shaft, Rgb(150, 152, 140));
        ruin.Fill((x, y) => shaft(x, y) && x > 5f, Rgb(112, 116, 104));
        ruin.Fill((x, y) => shaft(x, y) && !shaft(x, y + 1.5f), Rgb(86, 112, 78));
        return ruin.Save("RuinStone", new Vector2(0.5f, 0f));
    }

    // The forest's landmark: an overgrown temple ruin on a mossy mound, three crumbling
    // steps with a dark doorway, moss along their tops and vines down the front.
    static Sprite DrawJungleRuin()
    {
        var ruin = new PixelArt(44, 34);
        Color32 stone = Rgb(148, 150, 138), shade = Rgb(110, 114, 102), moss = Rgb(78, 108, 74);
        ruin.Fill(Ellipse(22f, 5f, 21f, 5f), Rgb(66, 94, 66));
        foreach ((int left, int right, int top) in new[] { (12, 32, 30), (7, 37, 21), (3, 41, 12) }) // the top step first: it's at the back
        {
            Shape step = (x, y) => x > left && x < right && y > 3f && y < top - ((int)(x - left) / 3 * 37 + left * 11) % 4; // crumbling in 3-pixel bites
            ruin.Fill(step, stone);
            ruin.Fill((x, y) => step(x, y) && x > 22f, shade);
            ruin.Fill((x, y) => step(x, y) && !step(x, y + 2f) && ((int)x / 4 + left) % 3 != 0, moss);
        }
        ruin.Fill((x, y) => Mathf.Abs(x - 22f) < 3f && y > 3f && y < 10f, Rgb(34, 40, 36)); // doorway
        foreach (int vine in new[] { 10, 16, 28, 34 })
            ruin.Fill((x, y) => (int)x == vine && y >= 13 + vine % 4 && y < 20f, moss);
        return ruin.Save("JungleRuin", new Vector2(0.5f, 0f));
    }

    // A chunk of rock floating over the sky fields, grass on top, its shadow on the ground below.
    static Sprite DrawFloatRock()
    {
        var rock = new PixelArt(12, 20);
        rock.Dither(Ellipse(6f, 2f, 4.5f, 1.8f), Rgb(84, 102, 98));
        Shape stone = (x, y) => y >= 7f && y < 15f && Mathf.Abs(x - 6f) < (y - 6f) * 0.6f; // an upside-down cone
        rock.Fill(stone, Rgb(138, 140, 150));
        rock.Fill((x, y) => stone(x, y) && x > 6f, Rgb(104, 106, 120));
        rock.Fill((x, y) => y >= 15f && y < 17f && Mathf.Abs(x - 6f) < 5.5f, Rgb(150, 186, 150));
        return rock.Save("FloatRock", new Vector2(0.5f, 0f));
    }

    // A cloud low over the sky fields, shaded underneath. The player walks under it.
    static Sprite DrawMapCloud()
    {
        var cloud = new PixelArt(34, 14);
        Shape puffs = Or(Ellipse(17f, 5f, 16f, 4f), Ellipse(11f, 8f, 6f, 4.5f), Ellipse(20f, 9f, 7f, 5f), Ellipse(27f, 6.5f, 5f, 3.5f));
        cloud.Fill(puffs, Rgb(236, 240, 246));
        cloud.Fill((x, y) => puffs(x, y) && !puffs(x, y - 2f), Rgb(196, 206, 222));
        return cloud.Save("MapCloud", new Vector2(0.5f, 0.5f));
    }

    // The sky's landmark: a white castle with golden roofs on a rock floating high over
    // its own shadow.
    static Sprite DrawSkyCastle()
    {
        const int lift = 26; // rows under the castle: its shadow, the gap, the rock
        PixelArt castle = FortressArt(44, 40, Rgb(236, 232, 220), Rgb(196, 192, 184), Rgb(198, 160, 72), Rgb(70, 64, 60), Rgb(70, 64, 60),
            (14, 30, 24, 'b'), (18, 26, 31, 'r'), (3, 11, 20, 'r'), (33, 41, 20, 'r'), (6, 38, 12, 'b'));

        var whole = new PixelArt(48, 40 + lift);
        whole.Dither(Ellipse(24f, 3f, 17f, 3f), Rgb(84, 102, 98));
        Shape rock = (x, y) => y >= 10f && y < lift && Mathf.Abs(x - 24f) < 3f + (y - 10f) * 1.25f; // an upside-down cone
        whole.Fill(rock, Rgb(128, 130, 142));
        whole.Fill((x, y) => rock(x, y) && x > 24f, Rgb(96, 98, 112));
        whole.Fill((x, y) => y >= lift - 2 && y < lift && Mathf.Abs(x - 24f) < 23.5f, Rgb(150, 186, 150));
        whole.Draw(castle, 2, lift - 1);
        return whole.Save("SkyCastle", new Vector2(0.5f, 0f));
    }

    // A castle built from blocks listed back to front: (left, right, top, style), where
    // style is 'r' for a pointed roof, 'b' for battlements, 'f' for battlements and a flag,
    // and 'x' for a broken, jagged top. Each block is lit on its left half and shaded on its right.
    static Sprite DrawFortress(string name, int width, int height, Color32 light, Color32 dark, Color32 roof, Color32 gate,
                               Color32 window, params (int left, int right, int top, char style)[] blocks) =>
        FortressArt(width, height, light, dark, roof, gate, window, blocks).Save(name, new Vector2(0.5f, 0f));

    static PixelArt FortressArt(int width, int height, Color32 light, Color32 dark, Color32 roof, Color32 gate,
                                Color32 window, params (int left, int right, int top, char style)[] blocks)
    {
        var castle = new PixelArt(width, height);
        foreach ((int left, int right, int top, char style) in blocks)
        {
            float middle = (left + right) / 2f;
            // Broken tops crumble in 3-pixel steps of uneven depth.
            Shape block = (x, y) => x > left && x < right && y > 1f && y < top - (style == 'x' ? ((int)(x - left) / 3 * 37 + left * 11) % 7 : 0);
            castle.Fill(block, light);
            castle.Fill((x, y) => block(x, y) && x > middle, dark);
            castle.Fill((x, y) => Mathf.Abs(x - middle) < 1f && y > top - 8f && y < top - 4f, window);

            if (style == 'r')
            {
                float half = (right - left) / 2f + 1f;
                castle.Fill((x, y) => y >= top && Mathf.Abs(x - middle) < half - (y - top) * 0.55f, roof);
            }
            else if (style == 'b' || style == 'f')
            {
                castle.Fill((x, y) => x > left && x < right && y >= top && y < top + 3f && (int)(x - left) / 2 % 2 == 0, light);
                if (style == 'f')
                {
                    int pole = (int)middle;
                    castle.Fill((x, y) => (int)x == pole && y >= top && y < top + 9f, Rgb(52, 48, 50));
                    castle.Fill((x, y) => x > pole + 1 && x < pole + 6 && y >= top + 5f && y < top + 9f, Rgb(150, 56, 52));
                }
            }
        }

        float center = width / 2f;
        castle.Fill((x, y) => Mathf.Abs(x - center) < 3f && y > 1f && y < (Mathf.Abs(x - center) < 2f ? 9f : 8f), gate);
        return castle;
    }

    // Trees, rocks and spires scattered over each region, kept clear of the castles,
    // the level spots, the water and the lava. A fixed seed means every rebuild puts
    // them in the same places.
    static void ScatterDecor(Transform parent, MapArt art)
    {
        var random = new System.Random(2026);
        var taken = new List<(Vector2 position, float radius)> { (MapPlayerStart, 0.4f) };
        for (int world = 0; world < MapWorlds.Length; world++)
        {
            taken.Add((LandmarkPosition(world) + new Vector2(0f, 0.35f), 0.7f));
        }
        foreach (var level in MapLevels())
            taken.Add((LevelSpot(level.territory, level.level), 0.4f));

        Shape keepOut = Or(new[] { Stroke(Scaled(River), 16f), (Shape)((x, y) => FrozenLake(x, y)) }
            .Concat(LavaCracks.Select(crack => Stroke(Scaled(crack), 8f)))
            .Concat(WorldTrails ? Trails.Select(trail => Stroke(TrailPixels(trail), 12f)) : new Shape[0]).ToArray());

        void Scatter(Region region, Sprite sprite, int count, float colliderRadius)
        {
            for (int placed = 0, tries = 0; placed < count && tries < count * 200; tries++)
            {
                int x = random.Next(0, MapWidth);
                int y = random.Next(0, MapHeight);
                if (!OnIsland(x, y, 0.1f) || RegionAt(x, y) != region || keepOut(x, y))
                    continue;

                Vector2 position = MapToWorld(x, y);
                if (taken.Any(spot => Vector2.Distance(spot.position, position) < spot.radius + 0.18f))
                    continue;

                taken.Add((position, 0.1f));
                GameObject decor = SpriteChild(sprite.name, parent, sprite, Color.white, 0, position, Vector2.one);
                var collider = decor.AddComponent<CircleCollider2D>();
                collider.radius = colliderRadius;
                collider.offset = new Vector2(0f, colliderRadius);
                placed++;
            }
        }

        Scatter(Region.Forest, art.jungleTree, 90, 0.06f);
        Scatter(Region.Forest, art.ruinStone, 10, 0.1f);
        Scatter(Region.Center, art.boulder, 12, 0.1f);
        Scatter(Region.Center, art.deadTree, 10, 0.05f); // burnt in the war
        Scatter(Region.Snow, art.snowPine, 48, 0.06f);
        Scatter(Region.Snow, art.boulder, 10, 0.1f);
        Scatter(Region.Air, art.floatRock, 22, 0.1f);
        Scatter(Region.Lava, art.spire, 34, 0.1f);
        Scatter(Region.Lava, art.deadTree, 12, 0.05f);

        // Clouds low over the sky fields. He walks under them (they block nothing), and
        // they keep clear of its level spots and castle so those stay in view.
        Vector2[] keepClear = MapLevels().Where(level => MapWorlds[level.territory].region == Region.Air)
            .Select(level => LevelSpot(level.territory, level.level)).ToArray();
        var clouds = new List<Vector2>();
        for (int tries = 0; clouds.Count < 9 && tries < 2000; tries++)
        {
            int x = random.Next(0, MapWidth), y = random.Next(0, MapHeight);
            Vector2 position = MapToWorld(x, y);
            if (!OnIsland(x, y, 0.05f) || RegionAt(x, y) != Region.Air || clouds.Any(cloud => Vector2.Distance(cloud, position) < 1.1f) ||
                keepClear.Any(spot => Vector2.Distance(spot, position) < 0.8f))
                continue;

            clouds.Add(position);
            SpriteChild("Cloud", parent, art.cloud, new Color(1f, 1f, 1f, 0.8f), 40, position, Vector2.one);
        }
    }

    // Keeps the player on land: a loop along the coast, just inside the shoreline.
    static void CreateCoastCollider(Transform parent)
    {
        var points = new Vector2[145];
        for (int i = 0; i < points.Length; i++)
        {
            float angle = i / 144f * 2f * Mathf.PI;
            float reach = CoastRadius(angle) - 0.02f;
            points[i] = MapToWorld(IslandCenter.x + Mathf.Cos(angle) * IslandRadius.x * reach,
                                   IslandCenter.y + Mathf.Sin(angle) * IslandRadius.y * reach);
        }

        var coast = new GameObject("Coast", typeof(EdgeCollider2D));
        coast.transform.SetParent(parent);
        coast.GetComponent<EdgeCollider2D>().points = points;
    }

    // ----------------------------------------------------------------- menu art
    //
    // Pixel-art UI to match the game: a pixel font (drawn here, so no third-party font
    // is needed), panels framed in the logo's black and parchment, a slider, a little
    // sword that points at the selected menu item, and the title screen's night scenery.

    const string UIArtFolder = "Assets/Art/UI";
    const string LogoPath = UIArtFolder + "/Logo.png";
    const string MenuMusicPath = MusicFolder + "/Main_Menu.mp3";
    const string LevelMusicPath = MusicFolder + "/World_1.mp3";
    const string WorldMapMusicPath = MusicFolder + "/World_Map.mp3";

    // Each territory's stage and boss music (MapWorlds order; the ash's World 1 has its own).
    static readonly (string stages, string boss)[] TerritoryMusic =
        { default, ("Forest_Stages", "Forest_Boss"), ("ice_stages", "ice_boss"), ("Air_stages", "Air_boss"), ("Fire_Stages", "Fire_Boss") };

    // Plays this track (in Assets/Audio/Music) in the scene being built instead of World 1's.
    static void UseMusic(string track)
    {
        var source = GameObject.Find("LevelMusic").GetComponent<AudioSource>();
        source.clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{MusicFolder}/{track}.mp3")
                      ?? throw new FileNotFoundException($"No music {track}.mp3 in {MusicFolder}.");
    }

    // The music and the places' minute-long loops stream from disk instead of sitting in memory whole.
    static void StreamMusic()
    {
        foreach (string path in Directory.GetFiles(MusicFolder, "*.mp3").Concat(Directory.GetFiles("Assets/Audio/SFX/Environment/Ambience", "*.wav")))
        {
            var importer = (AudioImporter)AssetImporter.GetAtPath(path.Replace('\\', '/'));
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            if (settings.loadType == AudioClipLoadType.Streaming)
                continue;
            settings.loadType = AudioClipLoadType.Streaming;
            importer.defaultSampleSettings = settings;
            importer.SaveAndReimport();
        }
    }

    // Every sound effect by the event that plays it (see SoundBank and the event guides in
    // Assets/Audio/SFX), into Resources for Sfx. Every effect there must be used.
    static void CreateSoundBank()
    {
        var used = new HashSet<string>();
        AudioClip[] Clips(params string[] patterns) => patterns
            .SelectMany(pattern => Directory.GetFiles("Assets/Audio/SFX", pattern, SearchOption.AllDirectories)).Select(path => path.Replace('\\', '/'))
            .OrderBy(path => path).Where(used.Add).Select(AssetDatabase.LoadAssetAtPath<AudioClip>).ToArray();
        var bank = ScriptableObject.CreateInstance<SoundBank>();
        bank.stepStone = Clips("player_footstep_stone_*.wav");
        bank.stepGrass = Clips("player_footstep_grass_*.wav");
        bank.stepIce = Clips("player_footstep_ice_*.wav");
        bank.stepCastle = Clips("player_footstep_castle_*.wav");
        bank.stepLava = Clips("player_footstep_lava_*.wav");
        bank.stepCloud = Clips("player_footstep_cloud_*.wav");
        bank.jump = Clips("player_jump.wav");
        bank.jumpShort = Clips("player_jump_short.wav");
        bank.land = Clips("player_land_normal.wav");
        bank.landHeavy = Clips("player_land_heavy.wav");
        bank.landIce = Clips("player_land_ice.wav");
        bank.bounce = Clips("player_bounce_mushroom.wav");
        bank.windLaunch = Clips("player_launch_wind.wav");
        bank.gustLaunch = Clips("player_launch_airgust.wav");
        bank.swing = Clips("player_sword_swing_*.wav", "combat_sword_swing_*.wav"); // both packs' swings, for more variety
        bank.heavySwing = Clips("combat_sword_heavy_swing_*.wav");
        bank.heavyDouble = Clips("player_sword_heavy_double_*.wav");
        bank.draw = Clips("player_sword_draw.wav");
        bank.switchBlade = Clips("player_sword_switch.wav");
        bank.swordRun = Clips("player_sword_move_run.wav");
        bank.swordAir = Clips("player_sword_move_air.wav");
        bank.hurt = Clips("player_hurt_*.wav");
        bank.death = Clips("player_death.wav");
        bank.respawn = Clips("player_respawn.wav");
        bank.checkpoint = Clips("player_checkpoint.wav");
        bank.goal = Clips("player_goal.wav");
        bank.powerEmpty = Clips("player_power_empty.wav");
        bank.armorHit = Clips("combat_sword_armor_hit_*.wav");
        bank.wraithHit = Clips("combat_sword_wraith_hit_*.wav");
        bank.doorHit = Clips("combat_sword_door_hit_*.wav");
        bank.boulderSmash = Clips("combat_sword_boulder_smash_*.wav");
        bank.armorStagger = Clips("combat_armor_stagger_*.wav");
        bank.wraithStagger = Clips("combat_wraith_stagger_*.wav");
        bank.armorDeath = Clips("combat_armor_death_*.wav");
        bank.wraithDeath = Clips("combat_wraith_death_*.wav");
        bank.attackPrep = Clips("combat_enemy_attack_prep_*.wav");
        bank.attackSwing = Clips("combat_enemy_attack_swing_*.wav");
        bank.attackImpact = Clips("combat_enemy_attack_impact_*.wav");
        bank.bossHit = Clips("combat_boss_hit_*.wav");
        bank.bossStagger = Clips("combat_boss_stagger_*.wav");
        bank.bossDefeat = Clips("combat_boss_defeat_*.wav");
        bank.iceSlide = Clips("environment_ice_slide.wav");
        bank.icicleTremble = Clips("environment_ice_icicle_tremble.wav");
        bank.icicleFall = Clips("environment_ice_icicle_fall.wav");
        bank.iceShatter = Clips("environment_ice_shatter.wav");
        bank.updraft = Clips("environment_air_updraft.wav");
        bank.gustBurst = Clips("environment_air_pressure_burst.wav");
        bank.slabFall = Clips("environment_forest_ruin_stone_fall.wav");
        bank.cloudPuff = Clips("environment_air_cloud_puff.wav");
        bank.crustCrack = Clips("environment_lava_crust_crack.wav");
        bank.crustCollapse = Clips("environment_lava_crust_collapse.wav");
        bank.lavaWarning = Clips("environment_lava_warning_rumble.wav");
        bank.lavaRise = Clips("environment_lava_rise.wav");
        bank.lavaSink = Clips("environment_lava_sink.wav");
        bank.geyserWarning = Clips("environment_lava_geyser_warning.wav");
        bank.geyserEruption = Clips("environment_lava_geyser_eruption.wav");
        bank.menuHover = Clips("ui_menu_hover_*.wav");
        bank.menuSelect = Clips("ui_menu_select.wav");
        bank.menuConfirm = Clips("ui_menu_confirm.wav");
        bank.menuBack = Clips("ui_menu_back.wav");
        bank.menuDisabled = Clips("ui_menu_disabled.wav");
        bank.menuError = Clips("ui_menu_error.wav");
        bank.sceneChange = Clips("ui_scene_transition.wav");
        bank.optionsOpen = Clips("ui_options_open.wav");
        bank.optionsClose = Clips("ui_options_close.wav");
        bank.slider = Clips("ui_options_slider.wav");
        bank.popupOpen = Clips("ui_level_popup_open.wav");
        bank.popupClose = Clips("ui_level_popup_close.wav");
        bank.mapStep = Clips("map_footstep_*.wav");
        bank.nodeHover = Clips("map_node_hover.wav");
        bank.nodeInteract = Clips("map_node_interact.wav");
        bank.levelLocked = Clips("ui_level_locked.wav");
        bank.levelEnter = Clips("ui_level_enter.wav");
        bank.nodeCleared = Clips("map_node_cleared.wav");
        bank.nodeUnlocked = Clips("map_node_unlocked.wav");
        bank.finaleReveal = Clips("map_finale_reveal.wav");

        // Each place, in SoundBank.Where's order: its loops and their volume, and what's heard
        // there now and then (volume, seconds between; from the environment guide).
        SoundBank.Accent Now(string pattern, float volume, float min, float max) => new SoundBank.Accent { clips = Clips(pattern), volume = volume, every = new Vector2(min, max) };
        SoundBank.Place Place(SoundBank.Where where, string[] loops, float volume, params SoundBank.Accent[] accents) =>
            new SoundBank.Place { name = where.ToString(), loops = Clips(loops), volume = volume, accents = accents };
        bank.places = new[]
        {
            Place(SoundBank.Where.Battlefield, new[] { "ambience_battlefield_loop.wav" }, 0.7f,
                Now("environment_battlefield_ash_gust.wav", 0.5f, 25f, 60f), Now("environment_battlefield_ruin_wind.wav", 0.5f, 20f, 45f),
                Now("environment_battlefield_crow_distant.wav", 0.35f, 30f, 75f), Now("environment_battlefield_ember_burn.wav", 0.4f, 8f, 20f),
                Now("environment_battlefield_metal_debris.wav", 0.5f, 15f, 40f), Now("environment_battlefield_banner_flap.wav", 0.5f, 10f, 25f),
                Now("environment_battlefield_stone_fall_small.wav", 0.5f, 12f, 30f)),
            Place(SoundBank.Where.Forest, new[] { "ambience_forest_loop.wav" }, 0.7f,
                Now("environment_forest_leaves_move.wav", 0.5f, 6f, 15f), Now("environment_forest_wind.wav", 0.5f, 20f, 50f),
                Now("environment_forest_insect_bird_distant.wav", 0.35f, 10f, 30f), Now("environment_forest_thorn_move.wav", 0.5f, 10f, 25f),
                Now("environment_forest_mushroom_move.wav", 0.5f, 12f, 30f), Now("environment_forest_cave_echo_accent.wav", 0.4f, 40f, 90f)),
            Place(SoundBank.Where.Ice, new[] { "ambience_ice_loop.wav", "ambience_cave_loop.wav" }, 0.6f, // the ice caves' under the ice's
                Now("environment_ice_crack.wav", 0.6f, 20f, 50f), Now("environment_ice_wind_burst.wav", 0.5f, 15f, 40f),
                Now("environment_ice_snow_move.wav", 0.5f, 8f, 20f), Now("environment_cave_drip_*.wav", 0.4f, 5f, 12f),
                Now("environment_cave_resonance_accent.wav", 0.4f, 40f, 100f)),
            Place(SoundBank.Where.Sky, new[] { "ambience_sky_loop.wav" }, 0.75f,
                Now("environment_wind_gust_*.wav", 0.6f, 10f, 30f), Now("environment_air_floating_rock.wav", 0.5f, 12f, 30f),
                Now("environment_air_thunder_distant.wav", 0.5f, 45f, 120f)),
            Place(SoundBank.Where.Lava, new[] { "ambience_lava_loop.wav" }, 0.8f,
                Now("environment_lava_bubble_*.wav", 0.5f, 1.5f, 5f), Now("environment_lava_smoke_burst.wav", 0.6f, 6f, 18f),
                Now("environment_lava_ember_fall.wav", 0.4f, 4f, 12f)),
            Place(SoundBank.Where.Castle, new[] { "ambience_castle_loop.wav" }, 0.7f,
                Now("environment_castle_room_accent.wav", 0.4f, 40f, 90f), Now("environment_castle_stone_resonance.wav", 0.4f, 60f, 120f),
                Now("environment_castle_window_wind_distant.wav", 0.4f, 20f, 50f), Now("environment_castle_chain_banner_move.wav", 0.5f, 15f, 40f),
                Now("environment_castle_stone_creak_distant.wav", 0.4f, 25f, 60f)),
            Place(SoundBank.Where.Map, new[] { "ambience_worldmap_loop.wav", "map_ambience_loop.wav" }, 0.5f),
        };
        if (bank.places.Where((place, i) => place.name != ((SoundBank.Where)i).ToString()).Any())
            throw new System.Exception("ProjectBuilder: the sound bank's places aren't in SoundBank.Where's order.");

        string[] unused = Directory.GetFiles("Assets/Audio/SFX", "*.wav", SearchOption.AllDirectories).Select(path => path.Replace('\\', '/')).Where(path => !used.Contains(path)).ToArray();
        if (unused.Length > 0)
            throw new System.Exception("ProjectBuilder: sound effects nothing plays: " + string.Join(", ", unused));
        Directory.CreateDirectory("Assets/Resources");
        AssetDatabase.DeleteAsset("Assets/Resources/SoundBank.asset");
        AssetDatabase.CreateAsset(bank, "Assets/Resources/SoundBank.asset");
    }

    // The logo's parchment, plus gold for whatever is selected.
    static readonly Color Parchment = new Color32(236, 228, 206, 255);
    static readonly Color Gold = new Color32(255, 196, 64, 255);
    static readonly Color DisabledGray = new Color32(128, 124, 140, 255);

    // The pixel font is 7 pixels tall, so text sizes that are multiples of 7 keep its
    // pixels square: 21 = 3x, 28 = 4x (one scenery pixel on screen), 42 = 6x, 63 = 9x.
    const int TextSmall = 21;
    const int TextNormal = 28;
    const int TextLarge = 42;
    const int TextHuge = 63;

    // UI sprites are drawn at 50 pixels per unit; this makes each of their pixels 4 canvas
    // units, the same size as one pixel of TextNormal text.
    const float UIPixelMultiplier = 0.5f;

    class MenuArt
    {
        public Font font;
        public Sprite logo, frame, textBox, keyUp, keyDown, sliderTrack, sliderFill, sliderKnob, cursor;
        public Sprite heartFull, heartHalf, heartEmpty, humanHeart, humanHeartBeat, humanHeartDead;
        public Sprite moon;
    }

    // Static so the new scenes the builder opens don't unload these partway through.
    static MenuArt ui;

    static MenuArt CreateMenuArt()
    {
        EnsureFolder(UIArtFolder);

        // The knight's hearts after World 0. The half and empty ones are the same rows with
        // the red (r, d, h) swapped for the empty heart's dark (%).
        string[] heart =
        {
            ".kk...kk.",
            "khrk.krrk",
            "krrrkrrrk",
            "krrrrrrdk",
            ".krrrrdk.",
            "..krrdk..",
            "...kdk...",
            "....k....",
        };
        string Emptied(string row) => row.Replace('r', '%').Replace('d', '%').Replace('h', '%');

        var menuArt = new MenuArt
        {
            heartFull = PixelArt.FromRows(heart).Save("HeartFull", new Vector2(0.5f, 0.5f), default, UIArtFolder),
            heartHalf = PixelArt.FromRows(heart.Select(row => row.Substring(0, 5) + Emptied(row.Substring(5))).ToArray()).Save("HeartHalf", new Vector2(0.5f, 0.5f), default, UIArtFolder),
            heartEmpty = PixelArt.FromRows(heart.Select(Emptied).ToArray()).Save("HeartEmpty", new Vector2(0.5f, 0.5f), default, UIArtFolder),

            humanHeart = DrawHumanHeart("HumanHeart", 0f, false),
            humanHeartBeat = DrawHumanHeart("HumanHeartBeat", 0.55f, false),
            humanHeartDead = DrawHumanHeart("HumanHeartDead", 0f, true),

            font = CreatePixelFont(),

            frame = PixelArt.FromRows(
                "..kkkkkkkk..",
                ".kLLLLLLLLk.",
                "kLkkkkkkkkLk",
                "kLkNNNNNNkLk",
                "kLkNNNNNNkLk",
                "kLkNNNNNNkLk",
                "kLkNNNNNNkLk",
                "kLkNNNNNNkLk",
                "kLkNNNNNNkLk",
                "kLkkkkkkkkLk",
                ".kLLLLLLLLk.",
                "..kkkkkkkk.."
            ).Save("Frame", new Vector2(0.5f, 0.5f), new Vector4(3, 3, 3, 3), UIArtFolder),

            // The text box: a plain white border around black, like an old RPG's.
            textBox = PixelArt.FromRows(
                "wwwwww",
                "wwwwww",
                "wwkkww",
                "wwkkww",
                "wwwwww",
                "wwwwww"
            ).Save("TextBox", new Vector2(0.5f, 0.5f), new Vector4(2, 2, 2, 2), UIArtFolder),

            // A keyboard key for the tutorial, standing up with its side showing, and pressed
            // down. 9-sliced, so wide keys (Space) use them too.
            keyUp = PixelArt.FromRows(
                "kkkkkkkkkkkk..",
                "kLLLLLLLLLLk..",
                "kLLLLLLLLLLkk.",
                "kLLLLLLLLLLk,k",
                "kLLLLLLLLLLk,k",
                "kLLLLLLLLLLk,k",
                "kLLLLLLLLLLk,k",
                "kLLLLLLLLLLk,k",
                "kLLLLLLLLLLk,k",
                "kLLLLLLLLLLk,k",
                "kLLLLLLLLLLk,k",
                "kkkkkkkkkkkk,k",
                ".k,,,,,,,,,,,k",
                "..kkkkkkkkkkkk"
            ).Save("KeyUp", new Vector2(0.5f, 0.5f), new Vector4(2, 3, 3, 3), UIArtFolder),
            keyDown = PixelArt.FromRows(
                "..............",
                "..............",
                "..kkkkkkkkkkkk",
                "..kLLLLLLLLLLk",
                "..kLLLLLLLLLLk",
                "..kLLLLLLLLLLk",
                "..kLLLLLLLLLLk",
                "..kLLLLLLLLLLk",
                "..kLLLLLLLLLLk",
                "..kLLLLLLLLLLk",
                "..kLLLLLLLLLLk",
                "..kLLLLLLLLLLk",
                "..kLLLLLLLLLLk",
                "..kkkkkkkkkkkk"
            ).Save("KeyDown", new Vector2(0.5f, 0.5f), new Vector4(3, 1, 1, 3), UIArtFolder),

            sliderTrack = PixelArt.FromRows(
                ".kkkkkk.",
                "kNNNNNNk",
                "kNNNNNNk",
                "kNNNNNNk",
                "kNNNNNNk",
                ".kkkkkk."
            ).Save("SliderTrack", new Vector2(0.5f, 0.5f), new Vector4(2, 2, 2, 2), UIArtFolder),

            sliderFill = PixelArt.FromRows(
                ".kkkkkk.",
                "kYYYYYYk",
                "kyyyyyyk",
                "kyyyyyyk",
                "kooooook",
                ".kkkkkk."
            ).Save("SliderFill", new Vector2(0.5f, 0.5f), new Vector4(2, 2, 2, 2), UIArtFolder),

            // White so the slider can tint it parchment, or gold while selected.
            sliderKnob = PixelArt.FromRows(
                ".kkkkk.",
                "kwwwwwk",
                "kwwwwwk",
                "kwwwwwk",
                "kwwwwwk",
                "kwwwwwk",
                "klllllk",
                "klllllk",
                ".kkkkk."
            ).Save("SliderKnob", new Vector2(0.5f, 0.5f), default, UIArtFolder),

            // A little sword pointing right: grip, gold crossguard, steel blade.
            cursor = PixelArt.FromRows(
                "...kk.......",
                "..kyyk......",
                "kkkyykkkkkk.",
                "kWkyySSSSSSk",
                "kkkyykkkkkk.",
                "..kyyk......",
                "...kk......."
            ).Save("Cursor", new Vector2(0.5f, 0.5f), default, UIArtFolder),

            moon = DrawMoon(),
        };

        if (File.Exists(LogoPath))
        {
            ConfigureSprite(LogoPath, 100, new Vector2(0.5f, 0.5f), SpriteMeshType.FullRect, Vector4.zero);
            menuArt.logo = AssetDatabase.LoadAssetAtPath<Sprite>(LogoPath);
        }
        else
        {
            Debug.LogWarning($"ProjectBuilder: no logo at {LogoPath}; the main menu shows the title as text instead.");
        }

        return menuArt;
    }

    // A 5x7 pixel font. Capitals only: lowercase letters show as capitals.
    // Each glyph is 7 rows, top first, separated by spaces ('#' = ink).
    static readonly Dictionary<char, string> Glyphs = new Dictionary<char, string>
    {
        ['A'] = ".###. #...# #...# ##### #...# #...# #...#",
        ['B'] = "####. #...# #...# ####. #...# #...# ####.",
        ['C'] = ".###. #...# #.... #.... #.... #...# .###.",
        ['D'] = "####. #...# #...# #...# #...# #...# ####.",
        ['E'] = "##### #.... #.... ####. #.... #.... #####",
        ['F'] = "##### #.... #.... ####. #.... #.... #....",
        ['G'] = ".###. #...# #.... #.### #...# #...# .####",
        ['H'] = "#...# #...# #...# ##### #...# #...# #...#",
        ['I'] = "### .#. .#. .#. .#. .#. ###",
        ['J'] = "..### ...#. ...#. ...#. #..#. #..#. .##..",
        ['K'] = "#...# #..#. #.#.. ##... #.#.. #..#. #...#",
        ['L'] = "#.... #.... #.... #.... #.... #.... #####",
        ['M'] = "#...# ##.## #.#.# #.#.# #...# #...# #...#",
        ['N'] = "#...# #...# ##..# #.#.# #..## #...# #...#",
        ['O'] = ".###. #...# #...# #...# #...# #...# .###.",
        ['P'] = "####. #...# #...# ####. #.... #.... #....",
        ['Q'] = ".###. #...# #...# #...# #.#.# #..#. .##.#",
        ['R'] = "####. #...# #...# ####. #.#.. #..#. #...#",
        ['S'] = ".#### #.... #.... .###. ....# ....# ####.",
        ['T'] = "##### ..#.. ..#.. ..#.. ..#.. ..#.. ..#..",
        ['U'] = "#...# #...# #...# #...# #...# #...# .###.",
        ['V'] = "#...# #...# #...# #...# #...# .#.#. ..#..",
        ['W'] = "#...# #...# #...# #.#.# #.#.# #.#.# .#.#.",
        ['X'] = "#...# #...# .#.#. ..#.. .#.#. #...# #...#",
        ['Y'] = "#...# #...# .#.#. ..#.. ..#.. ..#.. ..#..",
        ['Z'] = "##### ....# ...#. ..#.. .#... #.... #####",
        ['0'] = ".###. #...# #..## #.#.# ##..# #...# .###.",
        ['1'] = ".#. ##. .#. .#. .#. .#. ###",
        ['2'] = ".###. #...# ....# ...#. ..#.. .#... #####",
        ['3'] = "####. ....# ....# .###. ....# ....# ####.",
        ['4'] = "...#. ..##. .#.#. #..#. ##### ...#. ...#.",
        ['5'] = "##### #.... ####. ....# ....# #...# .###.",
        ['6'] = ".###. #.... #.... ####. #...# #...# .###.",
        ['7'] = "##### ....# ...#. ..#.. .#... .#... .#...",
        ['8'] = ".###. #...# #...# .###. #...# #...# .###.",
        ['9'] = ".###. #...# #...# .#### ....# ....# .###.",
        [' '] = "... ... ... ... ... ... ...",
        ['!'] = "# # # # # . #",
        ['.'] = ". . . . . . #",
        [','] = ". . . . . # #",
        [':'] = ". # . . . # .",
        ['\''] = "# # . . . . .",
        ['-'] = "... ... ... ### ... ... ...",
        ['/'] = "....# ...#. ...#. ..#.. .#... .#... #....",
        ['?'] = ".###. #...# ....# ...#. ..#.. ..... ..#..",
        ['*'] = "..... #.#.# .###. ##### .###. #.#.# .....",
        ['<'] = "...# ..#. .#.. #... .#.. ..#. ...#",
        ['>'] = "#... .#.. ..#. ...# ..#. .#.. #...",
        ['('] = "..# .#. #.. #.. #.. .#. ..#",
        [')'] = "#.. .#. ..# ..# ..# .#. #..",
    };

    // Packs the glyphs into a small texture and builds a Unity font from it. The font's
    // own size is 7 (one unit per glyph pixel); a Text asking for size 28 draws it 4x.
    static Font CreatePixelFont()
    {
        const int cellWidth = 6, cellHeight = 8, columns = 16;
        var characters = Glyphs.Keys.ToList();
        int rows = Mathf.CeilToInt(characters.Count / (float)columns);
        int atlasWidth = cellWidth * columns, atlasHeight = cellHeight * rows;

        var atlas = new PixelArt(atlasWidth, atlasHeight);
        var characterInfo = new List<CharacterInfo>();
        for (int i = 0; i < characters.Count; i++)
        {
            string[] glyph = Glyphs[characters[i]].Split(' ');
            int left = i % columns * cellWidth;
            int bottom = (rows - 1 - i / columns) * cellHeight;
            atlas.Stamp(left, bottom, glyph.Select(row => row.Replace('#', 'w')).ToArray());

            int width = glyph[0].Length;
            var uvMin = new Vector2(left / (float)atlasWidth, bottom / (float)atlasHeight);
            var uvMax = new Vector2((left + width) / (float)atlasWidth, (bottom + 7) / (float)atlasHeight);

            // Letters are registered twice so lowercase text shows as capitals.
            char upper = characters[i];
            char lower = char.ToLowerInvariant(upper);
            foreach (char c in lower != upper ? new[] { upper, lower } : new[] { upper })
            {
                characterInfo.Add(new CharacterInfo
                {
                    index = c,
                    uvBottomLeft = uvMin,
                    uvBottomRight = new Vector2(uvMax.x, uvMin.y),
                    uvTopLeft = new Vector2(uvMin.x, uvMax.y),
                    uvTopRight = uvMax,
                    minX = 0,
                    maxX = width,
                    minY = 0,
                    maxY = 7,
                    advance = width + 1, // one pixel of space between letters
                });
            }
        }
        Texture2D texture = atlas.SaveTexture("PixelFont", UIArtFolder);

        string materialPath = $"{UIArtFolder}/PixelFont.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("UI/Default"));
            AssetDatabase.CreateAsset(material, materialPath);
        }
        material.mainTexture = texture;
        EditorUtility.SetDirty(material);

        // Updated in place on rebuilds so Text components keep pointing at the same font.
        string fontPath = $"{UIArtFolder}/PixelFont.fontsettings";
        var font = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
        if (font == null)
        {
            font = new Font("PixelFont");
            AssetDatabase.CreateAsset(font, fontPath);
        }
        font.material = material;
        font.characterInfo = characterInfo.ToArray();

        // Size and line height aren't exposed in the API for custom fonts, so set the stored values.
        var settings = new SerializedObject(font);
        SetNumber(settings, "m_FontSize", 7);
        SetNumber(settings, "m_LineSpacing", 10); // 7 pixels of letter + 3 between lines
        SetNumber(settings, "m_Ascent", 7);
        settings.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(font);
        return font;
    }

    static void SetNumber(SerializedObject target, string propertyName, float value)
    {
        SerializedProperty property = target.FindProperty(propertyName);
        if (property == null)
            Debug.LogWarning($"ProjectBuilder: {target.targetObject.GetType().Name} has no '{propertyName}'.");
        else if (property.propertyType == SerializedPropertyType.Integer)
            property.intValue = Mathf.RoundToInt(value);
        else
            property.floatValue = value;
    }

    static Sprite DrawMoon()
    {
        var moon = new PixelArt(30, 30);
        moon.Fill(Circle(15f, 15f, 13f), Palette['L']);
        moon.Fill(Circle(10f, 18f, 3f), Palette['M']);
        moon.Fill(Circle(19f, 9f, 2.2f), Palette['M']);
        moon.Fill(Circle(20f, 20f, 1.5f), Palette['M']);
        return moon.Save("Moon", new Vector2(0.5f, 0.5f));
    }

    // World 0's human heart: the body, the blue vena cava and pulmonary artery, and the
    // aorta arching over the top. `grow` swells it for the beat; `dead` turns it grey and cracks it.
    static Sprite DrawHumanHeart(string name, float grow, bool dead)
    {
        var art = new PixelArt(24, 26);
        Color32 red = Palette[dead ? '7' : 'r'], dark = Palette[dead ? '&' : 'd'], light = Palette[dead ? '6' : 'h'];
        Color32 vein = Palette[dead ? '&' : 'V'], veinLight = Palette[dead ? '7' : 'v'], outline = Palette['k'];
        Shape Line(float width, params float[] xy) =>
            Stroke(Enumerable.Range(0, xy.Length / 2).Select(i => new Vector2(xy[i * 2], xy[i * 2 + 1])).ToArray(), width);
        Shape Within(Shape inside, Shape shape) => (x, y) => inside(x, y) && shape(x, y);

        art.Fill(Line(3.2f, 6f, 12f, 6f, 22f), vein); // vena cava
        Shape aorta = Line(3f, 12f, 12f, 12f, 18.6f, 13.4f, 21.2f, 16.4f, 22f, 19f, 20.4f, 19.8f, 16.8f, 19.6f, 13.6f);
        art.Fill(aorta, red);
        art.OutlineOver(aorta, outline);
        art.Fill(Or(Line(1.7f, 13.4f, 21.4f, 12.8f, 24.2f), Line(1.7f, 16f, 22.2f, 16.2f, 24.6f), Line(1.7f, 18.6f, 21f, 19.8f, 23.4f)), red); // its branches
        Shape pulmonary = Line(2.8f, 10f, 12f, 9f, 16.2f, 7.6f, 18.4f);
        art.Fill(pulmonary, veinLight);
        art.OutlineOver(pulmonary, outline);

        float cos = Mathf.Cos(-35f * Mathf.Deg2Rad), sin = Mathf.Sin(-35f * Mathf.Deg2Rad);
        Shape ventricles = (x, y) => Mathf.Pow(((x - 11.2f) * cos + (y - 8.8f) * sin) / (7.7f + grow), 2) +
                                     Mathf.Pow(((y - 8.8f) * cos - (x - 11.2f) * sin) / (6.4f + grow), 2) <= 1f;
        Shape body = Or(ventricles, Circle(6.4f, 12.2f, 3.3f + grow * 0.5f), Circle(16f, 12.4f, 2.9f + grow * 0.5f));
        art.Fill(body, red);
        art.OutlineOver(body, outline);
        art.Fill(Within(body, (x, y) => (x - 11.2f) * 0.57f - (y - 8.8f) * 0.82f > 2.6f), dark); // shade toward the tip
        art.Fill(Within(body, Line(1.1f, 13f, 14.8f, 13.4f, 9.8f, 16f, 3.8f)), dark);            // the groove between the ventricles
        art.Fill(Within(body, Ellipse(7.2f, 10.6f, 2.2f, 1.3f)), light);                         // shine
        if (dead)
            art.Fill(Within(body, Line(1f, 9.6f, 15f, 11.2f, 11.6f, 9.8f, 9.2f, 12f, 6.2f, 10.8f, 3.2f)), outline); // crack
        art.Outline(outline);
        return art.Save(name, new Vector2(0.5f, 0.5f), default, UIArtFolder);
    }

    static Shape Circle(float centerX, float centerY, float radius) =>
        (x, y) => (x - centerX) * (x - centerX) + (y - centerY) * (y - centerY) <= radius * radius;

    static Shape Or(params Shape[] shapes) => (x, y) => shapes.Any(shape => shape(x, y));

    // A small pixel canvas. (0, 0) is the bottom-left pixel; shapes are tested at
    // pixel centers, so edges come out as clean pixel steps.
    class PixelArt
    {
        readonly int width;
        readonly int height;
        readonly Color32[] pixels;

        public PixelArt(int width, int height)
        {
            this.width = width;
            this.height = height;
            pixels = new Color32[width * height];
        }

        // A sprite typed out as rows of palette letters, top row first.
        public static PixelArt FromRows(params string[] rows)
        {
            foreach (string row in rows)
            {
                if (row.Length != rows[0].Length)
                    throw new System.ArgumentException($"Pixel rows must all be the same length: \"{row}\"");
            }

            var art = new PixelArt(rows[0].Length, rows.Length);
            art.Stamp(0, 0, rows);
            return art;
        }

        // Draws rows of palette letters with their bottom-left corner at (left, bottom).
        // '.' leaves the pixel as it is.
        public void Stamp(int left, int bottom, params string[] rows)
        {
            for (int row = 0; row < rows.Length; row++)
            {
                int y = bottom + rows.Length - 1 - row;
                for (int column = 0; column < rows[row].Length; column++)
                {
                    if (rows[row][column] != '.')
                        Set(left + column, y, Palette[rows[row][column]]);
                }
            }
        }

        public void Set(int x, int y, Color32 color)
        {
            if (x >= 0 && y >= 0 && x < width && y < height)
                pixels[y * width + x] = color;
        }

        public void Fill(Shape shape, Color32 color)
        {
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (shape(x + 0.5f, y + 0.5f))
                        pixels[y * width + x] = color;
                }
            }
        }

        // Like Fill, but only every other pixel in a checkerboard.
        public void Dither(Shape shape, Color32 color) => Fill((x, y) => ((int)x + (int)y) % 2 == 0 && shape(x, y), color);

        // A 1-pixel outline just outside everything drawn so far (side neighbors only,
        // so corners stay sharp).
        public void Outline(Color32 color)
        {
            var before = (Color32[])pixels.Clone();
            bool WasDrawn(int x, int y) => x >= 0 && y >= 0 && x < width && y < height && before[y * width + x].a > 0;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (!WasDrawn(x, y) && (WasDrawn(x - 1, y) || WasDrawn(x + 1, y) || WasDrawn(x, y - 1) || WasDrawn(x, y + 1)))
                        pixels[y * width + x] = color;
                }
            }
        }

        // Draws another canvas over this one, its bottom-left corner at (left, bottom).
        public void Draw(PixelArt other, int left, int bottom)
        {
            for (int y = 0; y < other.height; y++)
            {
                for (int x = 0; x < other.width; x++)
                {
                    if (other.pixels[y * other.width + x].a > 0)
                        Set(left + x, bottom + y, other.pixels[y * other.width + x]);
                }
            }
        }

        // A 1-pixel outline just outside a shape, only over what's already drawn: the edge
        // where it overlaps something behind it.
        public void OutlineOver(Shape shape, Color32 color)
        {
            var before = (Color32[])pixels.Clone();
            bool Inside(int x, int y) => x >= 0 && y >= 0 && x < width && y < height && shape(x + 0.5f, y + 0.5f);

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (!Inside(x, y) && before[y * width + x].a > 0 && (Inside(x - 1, y) || Inside(x + 1, y) || Inside(x, y - 1) || Inside(x, y + 1)))
                        pixels[y * width + x] = color;
                }
            }
        }

        // Saves the canvas as a PNG and imports it as a pixel-art sprite.
        public Sprite Save(string name, Vector2 pivot, Vector4 border = default, string folder = PlaceholderArtFolder, int pixelsPerUnit = RetroPixelsPerUnit)
        {
            string path = WritePng(name, folder);
            // Full Rect meshes are required for tiled and 9-sliced drawing.
            ConfigureSprite(path, pixelsPerUnit, pivot, SpriteMeshType.FullRect, border);
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        // Saves the canvas as a plain texture (the pixel font's letters).
        public Texture2D SaveTexture(string name, string folder)
        {
            string path = WritePng(name, folder);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.npotScale = TextureImporterNPOTScale.None; // keep the exact size so the letters line up
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        string WritePng(string name, string folder)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            string path = $"{folder}/{name}.png";
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            return path;
        }
    }

    // Pixel-art import settings: Sprite, Point filtering, no compression.
    // Smooth: for art drawn much bigger than it shows (the enemies' and bosses' 5x pixels, shrunk to
    // about 2 screen pixels each), mipmapped and filtered, so its pixels don't pop in and out as it moves;
    // at most 1024 wide (its 1600 shows about 700 wide at 1080p) and compressed, or the game is gigabytes.
    static void ConfigureSprite(string path, float pixelsPerUnit, Vector2 pivot, SpriteMeshType meshType, Vector4 border, bool smooth = false)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.filterMode = smooth ? FilterMode.Trilinear : FilterMode.Point;
        importer.textureCompression = smooth ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Uncompressed;
        importer.maxTextureSize = smooth ? 1024 : 2048;
        importer.mipmapEnabled = smooth;
        importer.alphaIsTransparency = true;
        importer.spritePixelsPerUnit = pixelsPerUnit;

        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteAlignment = (int)SpriteAlignment.Custom;
        settings.spritePivot = pivot;
        settings.spriteMeshType = meshType;
        settings.spriteBorder = border;
        importer.SetTextureSettings(settings);
        importer.SaveAndReimport();
    }

    // ------------------------------------------------------------- other assets

    static void CreateControls()
    {
        // Created once, so bindings you change in the Input Actions editor survive a rebuild.
        // Actions the game gains later are added to an existing file with their default keys.
        bool exists = File.Exists(ControlsPath);
        InputActionAsset asset = exists ? InputActionAsset.FromJson(File.ReadAllText(ControlsPath)) : ScriptableObject.CreateInstance<InputActionAsset>();
        asset.name = "GameControls";
        InputActionMap player = asset.FindActionMap("Player") ?? asset.AddActionMap("Player");
        bool changed = !exists;

        if (player.FindAction("Move") == null)
        {
            InputAction move = player.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            move.AddBinding("<Gamepad>/leftStick");
            move.AddBinding("<Gamepad>/dpad");
            changed = true;
        }

        changed |= AddButton(player, "Jump", "<Keyboard>/space", "<Keyboard>/w", "<Keyboard>/upArrow", "<Gamepad>/buttonSouth");
        changed |= AddButton(player, "Attack", "<Keyboard>/j", "<Keyboard>/x", "<Mouse>/leftButton", "<Gamepad>/buttonWest");
        // The bosses' powers (see PlayerPowers).
        changed |= AddButton(player, "Blade", "<Keyboard>/f", "<Gamepad>/buttonNorth");
        changed |= AddButton(player, "SwitchPower", "<Keyboard>/tab", "<Gamepad>/select");
        changed |= AddButton(player, "Ability", "<Keyboard>/e", "<Gamepad>/buttonEast");
        changed |= AddButton(player, "Ability2", "<Keyboard>/r", "<Gamepad>/rightShoulder");
        changed |= AddButton(player, "Ultimate", "<Keyboard>/q", "<Gamepad>/leftShoulder");
        changed |= AddButton(player, "Interact", "<Keyboard>/e", "<Keyboard>/enter", "<Keyboard>/numpadEnter", "<Gamepad>/buttonSouth");
        changed |= AddButton(player, "Back", "<Keyboard>/escape", "<Gamepad>/start");

        if (changed)
        {
            File.WriteAllText(ControlsPath, asset.ToJson());
            AssetDatabase.ImportAsset(ControlsPath);
        }
        Object.DestroyImmediate(asset);
    }

    // Adds a button with these default bindings, unless the map already has it. True if added.
    static bool AddButton(InputActionMap map, string actionName, params string[] bindings)
    {
        if (map.FindAction(actionName) != null)
            return false;

        InputAction action = map.AddAction(actionName, InputActionType.Button);
        foreach (string binding in bindings)
            action.AddBinding(binding);
        return true;
    }

    // The importer creates an InputActionReference sub-asset per action ("Player/Jump" etc.).
    static InputActionReference ActionReference(string actionPath)
    {
        InputActionReference reference = AssetDatabase.LoadAllAssetsAtPath(ControlsPath)
            .OfType<InputActionReference>()
            .Where(r => (r.hideFlags & HideFlags.HideInHierarchy) == 0) // skip hidden backwards-compatibility copies
            .FirstOrDefault(r => r.action != null && $"{r.action.actionMap.name}/{r.action.name}" == actionPath);

        if (reference == null)
            throw new System.Exception($"Action '{actionPath}' not found in {ControlsPath}. Delete that file and rebuild to recreate it.");
        return reference;
    }

    static PhysicsMaterial2D CreateNoFrictionMaterial()
    {
        var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>(NoFrictionPath);
        if (material == null)
        {
            material = new PhysicsMaterial2D("PlayerNoFriction");
            AssetDatabase.CreateAsset(material, NoFrictionPath);
        }

        // Zero friction stops the player sticking to walls when pushing into them mid-air.
        material.friction = 0f;
        material.bounciness = 0f;
        EditorUtility.SetDirty(material);
        return material;
    }

    // The map's levels (see MapLevels), rewritten on every build: change names in LevelNames.
    static void CreateWorldData()
    {
        var levels = MapLevels().ToList();
        var data = AssetDatabase.LoadAssetAtPath<WorldMapData>(WorldDataPath);
        bool created = data == null;
        if (created)
            data = ScriptableObject.CreateInstance<WorldMapData>();
        data.worlds = levels.Select((level, i) => new WorldInfo
        {
            displayName = level.name,
            sceneName = level.scene,
            requires = level.level == 0 || level.territory == 0 ? "" : levels[i - 1].scene,
        }).ToList();

        if (created)
            AssetDatabase.CreateAsset(data, WorldDataPath);
        else
            EditorUtility.SetDirty(data);
    }

    // ------------------------------------------------------------------- prefabs

    static Prefabs CreatePrefabs(Art art, PhysicsMaterial2D noFriction)
    {
        return new Prefabs
        {
            deathPoof = art.deathPoof, slash = art.slash, slashEdge = art.slashCore,
            sceneLoader = SavePrefab(new GameObject("SceneLoader", typeof(SceneLoader))),
            player = CreatePlayerPrefab(art, noFriction),
            platform = CreatePlatformPrefab(art),
            spikes = CreateSpikesPrefab(art),
            checkpoint = CreateCheckpointPrefab(art),
            goal = CreateGoalPrefab(art),
            mapPlayer = CreateMapPlayerPrefab(art),
            worldNode = CreateWorldNodePrefab(art),
            // Hit boxes over their bodies (the armor's sword and the wraith's trailing wisps don't hurt
            // on touch), and their blows' reach: the armor's sword, the wraith's swipe.
            // The headless knight walks and swings its sword overhead (the blow on the 5th frame);
            // the wraith floats until it sees him (5 across, 2.5 up or down), then hurls itself at him
            // (on the 3rd frame, 8 units a second; see Enemy's Hurls Itself).
            armor = CreateEnemyPrefab("Armor", art.armor, art.armorAttackFrames, new Vector2(0.4f, 0.9f), 0f, 0.8f, 0f, 3f, // a double swing (1 + 2) kills it
                new Vector2(0.45f, 0.4f), new Vector2(0.8f, 0.7f),
                ("walkFrames", art.armorWalkFrames), ("strikeFrame", 4), ("attackSound", 0), ("deathPoof", art.deathPoof)),
            wraith = CreateEnemyPrefab("Wraith", art.wraith, art.wraithAttackFrames, new Vector2(0.4f, 0.6f), 0.4f, 1.2f, 0.1f, 2f,
                new Vector2(0.45f, 0.65f), new Vector2(0.8f, 0.6f),
                ("walkFrames", art.wraithWalkFrames), ("strikeFrame", 2), ("hurlsItself", true), ("projectileSpeed", 8f), ("attackRange", 5f), ("attackHeight", 2.5f),
                ("spectral", true), ("attackSound", 1),
                ("deathPoof", art.deathPoof)),
            // The skeleton archer: slow, two hits, it shoots arrows straight at him from up to 7
            // units away, from its bow (the arrow loosed on the 6th frame).
            skeleton = CreateEnemyPrefab("Skeleton", art.skeleton, art.skeletonShootFrames, new Vector2(0.4f, 0.85f), 0f, 0.6f, 0f, 2f,
                new Vector2(0.45f, 0.55f), new Vector2(0.2f, 0.2f),
                ("walkFrames", art.skeletonWalkFrames), ("projectile", art.arrow), ("projectileSpeed", 7f), ("projectileScale", 1f),
                ("attackRange", 7f), ("attackHeight", 2.5f), ("attackFramesPerSecond", 10f), ("strikeFrame", 5), ("attackCooldown", 2f),
                ("attackSound", 0), ("deathPoof", art.deathPoof)),
            // The bosses: each lunges into its blow, hitting for a whole heart (the arena sets the rest, see BuildBossArena).
            // The animated ones walk, attack in their own ways and (the Shadow Man) crumble (see BossMoves).
            bosses = art.bosses.Select((sprite, i) => sprite == null ? null : CreateEnemyPrefab("Boss" + Path.GetFileNameWithoutExtension(BossSprites[i].file), sprite,
                Enumerable.Repeat(sprite, 4).ToArray(), new Vector2(DrawnSize(sprite).x * 0.6f, DrawnSize(sprite).y * 0.8f), BossFlies[i] ? 0.2f : 0f,
                1f, BossFlies[i] ? 0.15f : 0f, 10f, new Vector2(0.9f, 0.8f), new Vector2(1.6f, 1.4f),
                new (string, object)[] { ("lunge", 0.8f), ("attackSound", i == 1 || i == 5 ? 3 : 2) }.Concat(BossAnimationFields(i, art)).ToArray())).ToArray(),
            // The forest's Stone Hurler: slow and tough, it picks up a boulder and throws it at
            // him from up to 8 units away, even far above or below (a whole heart if it hits),
            // the throw from its hand at the release.
            hurler = CreateEnemyPrefab("Hurler", art.hurler[0], art.hurler.Skip(1).ToArray(), new Vector2(0.6f, 0.85f), 0f, 0.5f, 0f, 4f,
                new Vector2(0.51f, 0.72f), new Vector2(0.2f, 0.2f),
                ("projectile", art.boulder), ("attackRange", 8f), ("attackHeight", 4f), ("attackFramesPerSecond", 5f), ("strikeFrame", 3),
                ("attackCooldown", 2.4f), ("damage", 2), ("attackSound", 1), ("deathPoof", art.deathPoof)),
        };
    }

    // An enemy (see Enemy): its sprite, standing on its pivot, its attack frames and the
    // blow's reach, and a trigger over its body that hurts the knight on touch. Kinematic,
    // so the trigger moves with it. Sizes are in units.
    static GameObject CreateEnemyPrefab(string name, Sprite sprite, Sprite[] attackFrames, Vector2 hitSize, float hitBottom, float speed, float bobHeight, float health,
                                        Vector2 strikeOffset, Vector2 strikeSize, params (string, object)[] more)
    {
        var root = new GameObject(name);
        var renderer = root.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = 9; // just behind the knight; the ground (20) hides its feet like his

        root.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
        var hitBox = root.AddComponent<BoxCollider2D>();
        hitBox.isTrigger = true;
        hitBox.size = hitSize;
        hitBox.offset = new Vector2(0f, hitBottom + hitSize.y * 0.5f);

        var enemy = root.AddComponent<Enemy>();
        SetFields(enemy, ("spriteRenderer", renderer), ("speed", speed), ("bobHeight", bobHeight), ("health", health),
            ("attackFrames", attackFrames), ("strikeOffset", strikeOffset), ("strikeSize", strikeSize));
        SetFields(enemy, more);
        return SavePrefab(root);
    }

    static GameObject CreatePlayerPrefab(Art art, PhysicsMaterial2D noFriction)
    {
        var root = new GameObject("Player") { tag = "Player", layer = LayerMask.NameToLayer(PlayerLayer) };
        // Drawn a bit smaller than the art. The collider scales with him; the ground check is in world units.
        const float playerScale = 0.55f;
        root.transform.localScale = Vector3.one * playerScale;

        var renderer = root.AddComponent<SpriteRenderer>();
        renderer.sprite = art.playerIdle;
        renderer.sortingOrder = 10;

        var body = root.AddComponent<Rigidbody2D>();
        body.constraints = RigidbodyConstraints2D.FreezeRotation;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

        // Sized to the visible body, not the canvas. The pivot is at his feet, so the box sits on it.
        var collider = root.AddComponent<BoxCollider2D>();
        collider.size = art.playerBodySize;
        collider.offset = new Vector2(0f, art.playerBodySize.y * 0.5f);
        collider.sharedMaterial = noFriction;

        var controller = root.AddComponent<PlayerController>();
        SetFields(root.AddComponent<PlayerHealth>(), ("player", controller), ("spriteRenderer", renderer));
        SetFields(controller,
            ("moveAction", ActionReference("Player/Move")),
            ("jumpAction", ActionReference("Player/Jump")),
            ("attackAction", ActionReference("Player/Attack")),
            ("groundLayers", LayerMask.GetMask(GroundLayer)),
            ("groundCheckSize", new Vector2(art.playerBodySize.x * 0.9f * playerScale, 0.1f)),
            ("spriteRenderer", renderer),
            ("playerAnimation", AddPlayerAnimation(root, art)));
        SetFields(root.AddComponent<PlayerPowers>(),
            ("bladeAction", ActionReference("Player/Blade")),
            ("switchAction", ActionReference("Player/SwitchPower")),
            ("abilityAction", ActionReference("Player/Ability")),
            ("ability2Action", ActionReference("Player/Ability2")),
            ("ultimateAction", ActionReference("Player/Ultimate")),
            ("attackAction", ActionReference("Player/Attack")),
            ("flames", art.flames),
            ("iceShards", art.iceShards),
            ("bolts", art.bolts),
            ("boulder", art.boulder),
            ("shield", art.shieldRing),
            ("swords", art.swords),
            ("powerBits", art.powerBits),
            ("player", controller),
            ("body", renderer));

        return SavePrefab(root);
    }

    // The knight's frame animations, played on the object's SpriteRenderer.
    static PlayerAnimation AddPlayerAnimation(GameObject target, Art art)
    {
        var animation = target.AddComponent<PlayerAnimation>();
        SetFields(animation,
            ("spriteRenderer", target.GetComponent<SpriteRenderer>()),
            ("idleFrames", art.playerIdleFrames),
            ("runFrames", art.playerRunFrames),
            ("jumpFrames", art.playerJumpFrames),
            ("attackFrames", art.playerAttackFrames),
            ("runningAttackFrames", art.playerRunningAttackFrames),
            ("jumpingAttackFrames", art.playerJumpingAttackFrames),
            ("bladeSkins.Array.size", art.bladeSkins.Length));
        for (int i = 0; i < art.bladeSkins.Length; i++)
        {
            PlayerAnimation.Skin skin = art.bladeSkins[i];
            string at = $"bladeSkins.Array.data[{i}].";
            SetFields(animation, (at + "idle", skin.idle), (at + "run", skin.run), (at + "jump", skin.jump),
                (at + "attack", skin.attack), (at + "runningAttack", skin.runningAttack), (at + "jumpingAttack", skin.jumpingAttack));
        }
        return animation;
    }

    // A ground block in Tiled mode: the sprite's 9-slice edges stay fixed and the soil in
    // the middle repeats. The sprite is drawn in front of the knight and reaches 0.053
    // (GroundBladeHeight) above the collider: blades of grass that his boots stand in.
    // To resize one by hand, give the Sprite Renderer the Box Collider 2D's width and
    // 0.053 more height, and keep the collider's Offset Y at -0.027. (Leave the collider's
    // Auto Tiling off: with a bordered sprite it builds the wrong shape.)
    static GameObject CreatePlatformPrefab(Art art)
    {
        var root = new GameObject("Platform") { layer = LayerMask.NameToLayer(GroundLayer) };

        var renderer = root.AddComponent<SpriteRenderer>();
        renderer.sprite = art.levelGround;
        renderer.drawMode = SpriteDrawMode.Tiled;
        renderer.size = new Vector2(4f, 1f + GroundBladeHeight);
        renderer.sortingOrder = 20; // in front of the knight (10)

        var collider = root.AddComponent<BoxCollider2D>();
        collider.size = new Vector2(4f, 1f);
        collider.offset = new Vector2(0f, -GroundBladeHeight * 0.5f);

        return SavePrefab(root);
    }

    // A strip of spikes. Change the Sprite Renderer's Width to make it longer (multiples of 0.32 look best).
    static GameObject CreateSpikesPrefab(Art art)
    {
        var root = new GameObject("Spikes");

        var renderer = root.AddComponent<SpriteRenderer>();
        renderer.sprite = art.spikes;
        renderer.drawMode = SpriteDrawMode.Tiled;
        renderer.size = new Vector2(1.92f, 0.32f);
        renderer.sortingOrder = 1;

        var trigger = root.AddComponent<BoxCollider2D>();
        trigger.isTrigger = true;
        trigger.autoTiling = true;
        trigger.size = renderer.size;
        trigger.offset = new Vector2(0f, renderer.size.y * 0.5f);

        root.AddComponent<DeathZone>();
        return SavePrefab(root);
    }

    static GameObject CreateCheckpointPrefab(Art art)
    {
        // The root sits on the ground; the pole's base is at the pivot.
        var root = new GameObject("Checkpoint");

        var trigger = root.AddComponent<BoxCollider2D>();
        trigger.isTrigger = true;
        trigger.size = new Vector2(0.8f, 2.2f);
        trigger.offset = new Vector2(0f, 1.1f);

        SpriteChild("Pole", root.transform, art.flagPole, Color.white, 2, Vector2.zero, Vector2.one);
        GameObject flag = SpriteChild("Flag", root.transform, art.flag, Color.gray, 3, new Vector2(0.01f, 1.18f), Vector2.one);

        SetFields(root.AddComponent<Checkpoint>(),
            ("flag", flag.GetComponent<SpriteRenderer>()),
            ("inactiveColor", new Color(0.42f, 0.42f, 0.44f)),
            ("activeColor", new Color(0.62f, 0.7f, 0.55f))); // a muted green that still reads as "reached"
        return SavePrefab(root);
    }

    static GameObject CreateGoalPrefab(Art art)
    {
        var root = new GameObject("Goal");

        var trigger = root.AddComponent<BoxCollider2D>();
        trigger.isTrigger = true;
        trigger.size = new Vector2(1.2f, 3f);
        trigger.offset = new Vector2(0f, 1.5f);

        SpriteChild("Gate", root.transform, art.goal, Color.white, 2, Vector2.zero, Vector2.one);

        root.AddComponent<LevelGoal>();
        return SavePrefab(root);
    }

    static GameObject CreateMapPlayerPrefab(Art art)
    {
        var root = new GameObject("MapPlayer") { tag = "Player", layer = LayerMask.NameToLayer(PlayerLayer) };

        var body = root.AddComponent<Rigidbody2D>();
        body.gravityScale = 0f; // top-down: no gravity
        body.constraints = RigidbodyConstraints2D.FreezeRotation;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;

        // Small circle at the feet: only his feet bump into trees and rocks.
        var collider = root.AddComponent<CircleCollider2D>();
        collider.radius = 0.12f;
        collider.offset = new Vector2(0f, 0.08f);

        SpriteChild("Shadow", root.transform, art.shadow, Color.white, -1, new Vector2(0f, 0.02f), Vector2.one);
        GameObject visual = SpriteChild("Visual", root.transform, art.chibiWalkFrames[1], Color.white, 0, Vector2.zero, Vector2.one);

        // The chibi sheet is four directions of three frames: walking down (toward you), left,
        // up and right. Each cycle starts on the standing frame (the middle one facing down or
        // up, the last one facing sideways) and steps out to one side, then the other.
        Sprite[] Cycle(params int[] frames) => frames.Select(i => art.chibiWalkFrames[i]).ToArray();
        SetFields(root.AddComponent<WorldMapPlayer>(),
            ("moveAction", ActionReference("Player/Move")),
            ("interactAction", ActionReference("Player/Interact")),
            ("walkDown", Cycle(1, 0, 1, 2)),
            ("walkLeft", Cycle(5, 3, 5, 4)),
            ("walkUp", Cycle(7, 6, 7, 8)),
            ("walkRight", Cycle(11, 9, 11, 10)),
            ("spriteRenderer", visual.GetComponent<SpriteRenderer>()));

        return SavePrefab(root);
    }

    static GameObject CreateWorldNodePrefab(Art art)
    {
        var root = new GameObject("WorldNode");

        // One trigger does two jobs: the player standing on it, and mouse hover/click.
        var trigger = root.AddComponent<CircleCollider2D>();
        trigger.isTrigger = true;
        trigger.radius = 0.35f;

        // Spots lie flat on the ground, under everything that stands on the map.
        GameObject glow = SpriteChild("Glow", root.transform, art.nodeGlow, Color.white, -81, Vector2.zero, Vector2.one);
        GameObject body = SpriteChild("Body", root.transform, art.nodeBody, Color.white, -80, Vector2.zero, Vector2.one);
        GameObject highlight = SpriteChild("Highlight", root.transform, art.nodeRing, Color.white, -79, Vector2.zero, Vector2.one);
        highlight.GetComponent<SpriteRenderer>().enabled = false; // WorldNode turns it on when highlighted
        Text label = CreateWorldLabel(root.transform, new Vector2(0f, -0.5f));
        GameObject sign = label.canvas.gameObject;
        sign.SetActive(false); // WorldNode shows the name sign while highlighted

        SetFields(root.AddComponent<WorldNode>(),
            ("openColor", new Color(0.45f, 0.62f, 0.85f)),   // calmer than pure blue and red, to suit the map
            ("lockedColor", new Color(0.7f, 0.3f, 0.3f)),
            ("body", body.GetComponent<SpriteRenderer>()),
            ("highlight", highlight.GetComponent<SpriteRenderer>()),
            ("glow", glow.GetComponent<SpriteRenderer>()),
            ("labelRoot", sign),
            ("label", label));

        return SavePrefab(root);
    }

    static GameObject SavePrefab(GameObject root)
    {
        string path = $"{PrefabsFolder}/{root.name}.prefab";
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    // -------------------------------------------------------------------- scenes

    static void BuildMainMenu(Prefabs prefabs, Art art)
    {
        NewScene();

        // Title screen: the hero on a burnt hillside, a ruined castle in the distance.
        Camera camera = CreateCamera(Palette[')']); // the ash sky's darkest grey
        AddPixelPerfectCamera(camera);
        CreateGlobalLight();
        Spawn(prefabs.sceneLoader, null, Vector2.zero);
        CreateTitleBackdrop(art, camera.transform);

        CreateMusic("MenuMusic", MenuMusicPath);

        Canvas canvas = CreateScreenCanvas("MenuCanvas", 0);

        if (ui.logo != null)
        {
            var logo = CreateUIObject("Logo", canvas.transform).gameObject.AddComponent<Image>();
            logo.sprite = ui.logo;
            logo.raycastTarget = false;
            // Exactly 3x the logo's own size, so its pixels stay square at 1080p.
            Place(logo.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -230f), logo.sprite.rect.size * 3f);
        }
        else
        {
            Text title = CreateText(canvas.transform, "Title", GameTitle, TextHuge, Parchment);
            AddPixelShadow(title);
            Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -230f), new Vector2(1600f, 100f));
        }

        // The main items in a column (World Map only once World 0 is beaten, see MainMenu). The
        // column sits a little right of center so the items plus the sword cursor on their left look centered.
        RectTransform mainPanel = CreateUIObject("MainPanel", canvas.transform);
        Place(mainPanel, new Vector2(0.5f, 0.5f), new Vector2(60f, -188f), new Vector2(260f, 288f)); // its top where three items had it
        var mainGroup = mainPanel.gameObject.AddComponent<CanvasGroup>();
        var column = mainPanel.gameObject.AddComponent<VerticalLayoutGroup>();
        column.spacing = 16f;
        column.childAlignment = TextAnchor.UpperLeft;
        column.childControlWidth = true;
        column.childControlHeight = true;
        column.childForceExpandWidth = false;
        column.childForceExpandHeight = false;

        Button play = CreateMenuItem(mainPanel, "Play", TextLarge, new Vector2(260f, 60f), out _);
        Button worldMap = CreateMenuItem(mainPanel, "World Map", TextLarge, new Vector2(260f, 60f), out _);
        Button options = CreateMenuItem(mainPanel, "Options", TextLarge, new Vector2(260f, 60f), out _);
        Button quit = CreateMenuItem(mainPanel, "Quit", TextLarge, new Vector2(260f, 60f), out _);

        // Options panel, hidden until Options is pressed.
        RectTransform optionsPanel = CreatePanel("OptionsPanel", canvas.transform, new Vector2(0f, -170f), new Vector2(880f, 400f));

        Text optionsTitle = CreateText(optionsPanel, "Title", "Options", TextLarge, Parchment);
        AddPixelShadow(optionsTitle);
        Place(optionsTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(700f, 60f));

        Text volumeLabel = CreateText(optionsPanel, "VolumeLabel", "Master Volume", TextNormal, Parchment, TextAnchor.MiddleLeft);
        AddPixelShadow(volumeLabel);
        Place(volumeLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-180f, 10f), new Vector2(360f, 48f));

        Slider volume = CreateSlider(optionsPanel);
        Place((RectTransform)volume.transform, new Vector2(0.5f, 0.5f), new Vector2(200f, 10f), new Vector2(320f, 48f));

        Button back = CreateMenuItem(optionsPanel, "Back", TextLarge, new Vector2(160f, 60f), out _);
        Place((RectTransform)back.transform, new Vector2(0.5f, 0f), new Vector2(40f, 80f), new Vector2(160f, 60f));

        var optionsMenu = optionsPanel.gameObject.AddComponent<OptionsMenu>();
        SetFields(optionsMenu,
            ("volumeSlider", volume),
            ("backButton", back),
            ("backAction", ActionReference("Player/Back")));
        optionsPanel.gameObject.SetActive(false);

        var menu = new GameObject("MainMenu").AddComponent<MainMenu>();
        SetFields(menu,
            ("playButton", play),
            ("worldMapButton", worldMap),
            ("optionsButton", options),
            ("quitButton", quit),
            ("mainPanel", mainGroup),
            ("optionsMenu", optionsMenu));

        CreateEventSystem(play.gameObject);
        SaveScene(SceneNames.MainMenu);
    }

    // The title screen's scenery, in the levels' quiet style: an ash-grey sky with a dim moon,
    // far mountains, the ruined castle smoking on the hill to the right, dark hills with dead
    // trees, and the hero on the burnt grass, with ash falling. Laid out for the 9.6 x 5.4 unit
    // view at 1080p (larger windows just see more).
    static void CreateTitleBackdrop(Art art, Transform camera)
    {
        Transform backdrop = new GameObject("Backdrop").transform;

        TileSprite(SpriteChild("AshSky", backdrop, art.ashSky, Color.white, -100, new Vector2(0f, -1.95f), Vector2.one), new Vector2(30f, art.ashSky.bounds.size.y));
        SpriteChild("Moon", backdrop, ui.moon, new Color(0.8f, 0.78f, 0.74f, 0.6f), -96, new Vector2(3.5f, 1.75f), Vector2.one); // dim through the ash
        TileSprite(SpriteChild("Mountains", backdrop, art.mountains, Color.white, -80, new Vector2(0f, -2.2f), Vector2.one), new Vector2(30f, art.mountains.bounds.size.y));

        // The castle sits behind the hill on the right, half the size it is in the level.
        Transform castle = SpriteChild("RuinedCastle", backdrop, art.ruinedCastle, Color.white, -64, new Vector2(3.3f, -0.95f), Vector2.one * 0.5f).transform;
        SpriteChild("SmokePlume", castle, art.smokePlume, new Color(1f, 1f, 1f, 0.45f), -65, RuinPoint(RuinSmoke[1]), Vector2.one);
        foreach (float x in new[] { -6f, -1.2f, 3.3f, 7.6f })
            SpriteChild("Hill", backdrop, art.levelHillBig, Color.white, -62, new Vector2(x, -2f), Vector2.one);
        foreach (float x in new[] { -3.8f, 1.4f, 5.6f })
            SpriteChild("Hill", backdrop, art.levelHillSmall, Color.white, -60, new Vector2(x, -2f), Vector2.one);
        foreach (float x in new[] { -2.2f, 2.6f })
            SpriteChild("Bush", backdrop, art.bush, Color.white, -10, new Vector2(x, -1.9f), Vector2.one);

        // Burnt grass along the bottom, drawn in front of the hero so his boots stand in it.
        TileSprite(SpriteChild("Ground", backdrop, art.levelGround, Color.white, 20, new Vector2(0f, -2.5f), Vector2.one), new Vector2(24f, 1.2f));
        AddPlayerAnimation(SpriteChild("Hero", backdrop, art.playerIdle, Color.white, 10, new Vector2(-3.2f, -1.9f - GroundBladeHeight), Vector2.one), art);
        CreateAsh(camera, new Vector3(0f, 3.6f, 10f), 14f, 22f); // above the view; z 10 is in front of the camera
    }

    static void TileSprite(GameObject spriteObject, Vector2 size)
    {
        var renderer = spriteObject.GetComponent<SpriteRenderer>();
        renderer.drawMode = SpriteDrawMode.Tiled;
        renderer.size = size;
    }

    // World 0: a linear walk with no jumps or hazards. He crosses the ash-covered battlefield,
    // passes through the fallen castle's broken gateway, and walks the length of its roofless
    // hall to the inner gate, with text boxes along the way.
    static void BuildLevel00(Prefabs prefabs, Art art)
    {
        // The text boxes are written by hand in the hierarchy, so they're carried over.
        if (NewSceneKeeping(SceneNames.Level00, "Dialogue") == null)
            CreateDefaultDialogue();
        Transform level = CreateFallenCastle(prefabs, art);
        Spawn(prefabs.goal, level, new Vector2(FallenCastleEnd - 2f, 0f));

        // A closer view than Level 1's (the knight is about a fifth of the screen): it's
        // flat, so nothing needs the extra height.
        PlayerController player = CreateLevelBasics(prefabs, level, FallenCastleEnd, new Vector2(2f, 0.05f), SceneNames.Level01, 4.6f);
        CreateAmbience(SoundBank.Where.Battlefield);
        CreateDialogueBox(player);
        CreateMovementTutorial(player);
        UseMusic("Tutorial_Level");
        SetFields(Object.FindAnyObjectByType<LevelManager>(), ("dyingHeart", CreateHumanHeart()));
        SaveScene(SceneNames.Level00);
    }

    // World 0's battlefield and fallen castle (also the Reckoning's): one flat floor the whole
    // way, so nothing catches his feet, with flagstones drawn over it inside the castle
    // (they have no collider of their own).
    const float FallenCastleEnd = 84f, FallenCastleGate = 44f;

    static Transform CreateFallenCastle(Prefabs prefabs, Art art)
    {
        Transform level = new GameObject("Level").transform;
        Transform ground = new GameObject("Ground").transform;
        ground.SetParent(level);
        Platform(prefabs, ground, 0f, FallenCastleEnd, 0f, 3f);
        GameObject flagstones = SpriteChild("CastleFloor", ground, art.castleFloor, Color.white, 21,
            new Vector2((FallenCastleGate + FallenCastleEnd) * 0.5f, -(3f - GroundBladeHeight) * 0.5f), Vector2.one);
        TileSprite(flagstones, new Vector2(FallenCastleEnd - FallenCastleGate, 3f + GroundBladeHeight));
        CreateFallenCastleBackdrop(level, art, FallenCastleEnd, FallenCastleGate);
        return level;
    }

    // The keep, once every level is cleared (see Reckoning): World 0's battlefield and castle
    // again, emptied, and the great black shadow waiting in the middle of the hall where his
    // heart stopped, black smoke rising off it. Its choice (in the text box's place), the
    // black bars that close in, his human heart for leaving; for staying, the Shadow Man as the
    // final boss where the shadow stands (switched off till then), the walls that close the
    // fight in, and the gold he rises in. Beating it rolls the credits.
    static void BuildReckoning(Prefabs prefabs, Art art)
    {
        NewScene();
        const float meetX = 60f, shadowX = 64.5f;
        Transform level = CreateFallenCastle(prefabs, art);
        Transform shadow = new GameObject("Shadow").transform;
        shadow.SetParent(level);
        shadow.position = new Vector2(shadowX, 0f);
        GameObject look = SpriteChild("Look", shadow, art.greatShadow, Color.white, 9, Vector2.zero, new Vector2(-1f, 1f)); // facing him
        CreateAsh(shadow, new Vector3(0f, 0.5f, 0f), 1.8f, 2.5f, "Smoke", new Color32(24, 18, 28, 190), new Color32(8, 6, 10, 140),
            new Vector2(-0.15f, 0.3f), new Vector2(0.15f, 0.8f), new Vector2(0.4f, 0.9f), 5f, art.smokePuff, 8);

        const float viewHeight = 4.6f;
        PlayerController player = CreateLevelBasics(prefabs, level, FallenCastleEnd, new Vector2(2f, 0.05f), SceneNames.Credits, viewHeight);
        CreateAmbience(SoundBank.Where.Castle);
        Camera camera = Camera.main;
        var follow = camera.GetComponent<CameraFollow>();
        SetFields(follow, ("onlyScrollForward", false)); // he runs back out in one ending
        UseMusic("Final_Boss");

        // The fight: 12 units of the hall around the shadow, walled in once it starts.
        const float fightLeft = meetX - 1.5f, fightWidth = 12f;
        GameObject boss = Spawn(prefabs.bosses[BossSprites.Length - 1], level, new Vector2(shadowX, 0f), "Shadow Man");
        SetFields(boss.GetComponent<Enemy>(),
            ("isBoss", true), ("health", 16f), ("damage", 2), ("patrolDistance", 5f), ("speed", 1.8f), ("attackCooldown", 1.4f),
            ("finisher", CreateBossFinisher(art, 0)));
        var power = art.powerBits; // in ShadowElements.Element's order: fire, ice, stone, wind
        SetFields(boss.AddComponent<ShadowElements>(), ("fireball", art.giantFireball),
            ("bits", new[] { power[(int)PlayerPowers.Power.Fire], power[(int)PlayerPowers.Power.Ice], power[(int)PlayerPowers.Power.Stone], power[(int)PlayerPowers.Power.Storm] }));
        boss.SetActive(false);
        PrefabUtility.RecordPrefabInstancePropertyModifications(boss);
        Transform walls = new GameObject("FightWalls").transform;
        walls.SetParent(level);
        Wall(walls, "Left", new Vector2(fightLeft - 0.5f, 4.5f), new Vector2(1f, 15f));
        Wall(walls, "Right", new Vector2(fightLeft + fightWidth + 0.5f, 4.5f), new Vector2(1f, 15f));
        walls.gameObject.SetActive(false);
        Canvas goldCanvas = CreateScreenCanvas("Gold", 18);
        RectTransform goldCover = CreateUIObject("Cover", goldCanvas.transform);
        Stretch(goldCover);
        Image gold = goldCover.gameObject.AddComponent<Image>();
        gold.color = Color.clear;
        gold.raycastTarget = false;
        CreateHeartBar(player);
        CreateDialogueBox(player);
        HumanHeart heart = CreateHumanHeart();
        SetFields(heart, ("pulse", camera));
        heart.gameObject.SetActive(false);

        Canvas barsCanvas = CreateScreenCanvas("Bars", 15);
        RectTransform Bar(string name, float edge)
        {
            RectTransform bar = CreateUIObject(name, barsCanvas.transform);
            bar.anchorMin = new Vector2(0f, edge);
            bar.anchorMax = new Vector2(1f, edge);
            bar.pivot = new Vector2(0.5f, edge);
            bar.sizeDelta = Vector2.zero; // closed in by Reckoning
            var image = bar.gameObject.AddComponent<Image>();
            image.color = Color.black;
            image.raycastTarget = false;
            return bar;
        }

        Canvas choiceCanvas = CreateScreenCanvas("Choice", 25);
        RectTransform panel = CreatePanel("Choices", choiceCanvas.transform, new Vector2(0f, 340f), new Vector2(1500f, 280f));
        panel.GetComponent<Image>().sprite = ui.textBox;
        Text ask = CreateText(panel, "Ask", "* What will you do?", TextLarge, Color.white, TextAnchor.UpperLeft);
        Place(ask.rectTransform, new Vector2(0f, 1f), new Vector2(476f, -66f), new Vector2(840f, 60f));
        Button Choice(string label, int row)
        {
            Button button = CreateMenuItem(panel, label, TextLarge, new Vector2(760f, 56f), out _);
            Place((RectTransform)button.transform, new Vector2(0f, 1f), new Vector2(560f, -122f - row * 50f), new Vector2(760f, 50f));
            return button;
        }
        Button leave = Choice("Leave", 0), stay = Choice("Stay", 1);
        CreateEventSystem(null);

        SetFields(new GameObject("Reckoning").AddComponent<Reckoning>(),
            ("player", player), ("cameraFollow", follow), ("shadow", look.GetComponent<SpriteRenderer>()), ("meetX", meetX),
            ("shotCorner", new Vector2(meetX - 2.5f, -viewHeight / 6f)), ("shotSize", new Vector2(shadowX - meetX + 5.5f, viewHeight)),
            ("speech", new[] // the shadow's, in red
            {
                "...So. My pawn comes home.",
                "You know this hall. This is where your heart stopped, at the very beginning.",
                "That was my doing. I killed you here.",
                "Then I stood you back up. A pawn that can't stay dead. Every fall, every respawn... that was me.",
                "The four lords hid their powers behind their castle walls, where I could never reach them.",
                "But you could. Fire. Ice. Storm. Stone. You carried every one of them back to me.",
                "So here is my offer. Leave the powers with me, and walk out of here alive. A real heart.",
                "Or stay, and raise that sword against the one who made you.",
            }.Select(line => DialogueBox.Boss + line).ToArray()),
            ("leaveReply", new[] { DialogueBox.Boss + "A wise pawn.", DialogueBox.Boss + "There. Your heart is your own again. Go. Run. Live." }),
            ("stayReply", new[] { DialogueBox.Boss + "...So be it.", DialogueBox.Boss + "Then I'll take them from you myself." }),
            ("struckDown", new[] { DialogueBox.Boss + "...There. Down you go, little pawn.", DialogueBox.Boss + "Your powers are mine now." }),
            ("lastWords", new[] { "...", "It's finally done", "...", "I want to go home", "I could use a shower..." }),
            ("music", GameObject.Find("LevelMusic").GetComponent<AudioSource>()),
            ("creditsMusic", AssetDatabase.LoadAssetAtPath<AudioClip>(MusicFolder + "/Credits.mp3")),
            ("risen", new[] { "But the powers you carried don't answer to it.", "They burn as one, golden, and your heart starts again.", "No more running." }),
            ("choices", panel.gameObject), ("leave", leave), ("stay", stay),
            ("bars", new Object[] { Bar("Top", 1f), Bar("Bottom", 0f) }),
            ("hearts", Object.FindAnyObjectByType<HeartBar>().gameObject), ("humanHeart", heart),
            ("boss", boss.GetComponent<Enemy>()), ("walls", walls.gameObject),
            ("fightCorner", new Vector2(fightLeft, -viewHeight / 6f)), ("fightWidth", fightWidth), ("gold", gold), ("powerBits", art.powerBits));
        CreateLevelIntro(player, "The Reckoning", art.sweepCovers[0], art.sweepGusts[0]);
        SaveScene(SceneNames.Reckoning);
    }

    // The credits, after either ending: rolling up a black screen to the main menu.
    static void BuildCredits(Prefabs prefabs)
    {
        NewScene();
        CreateCamera(Color.black);
        CreateGlobalLight();
        Spawn(prefabs.sceneLoader, null, Vector2.zero);
        AudioSource music = CreateMusic("CreditsMusic", MusicFolder + "/Credits.mp3");
        Canvas canvas = CreateScreenCanvas("Credits", 10);
        Text roll = CreateText(canvas.transform, "Roll", string.Join("\n", new[]
        {
            "TREMBLING STEEL", "", "", "", "A game by", "", "ONE MORE PIXEL", "", "", "", "Made with Unity",
            "", "", "", "", "THANK YOU FOR PLAYING",
        }), TextLarge, Parchment, TextAnchor.UpperCenter);
        AddPixelShadow(roll);
        RectTransform rect = roll.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 1f); // starts just below the screen
        rect.sizeDelta = new Vector2(1600f, 1500f);
        SetFields(canvas.gameObject.AddComponent<Credits>(), ("roll", rect), ("length", 1080f + 1500f), ("music", music),
            ("skipActions", new Object[] { ActionReference("Player/Interact"), ActionReference("Player/Back") }));
        SaveScene(SceneNames.Credits);
    }

    // World 0's single human heart (HumanHeart), top left, beating. At World 0's goal it
    // stops instead of "Level Complete!": LevelManager plays it, then loads Level 1. The
    // Reckoning's beats again in its ending.
    static HumanHeart CreateHumanHeart()
    {
        Canvas canvas = CreateScreenCanvas("Hearts", 10);
        var image = CreateUIObject("HumanHeart", canvas.transform).gameObject.AddComponent<Image>();
        image.sprite = ui.humanHeart;
        image.raycastTarget = false;
        Place(image.rectTransform, new Vector2(0f, 1f), new Vector2(96f, -96f), ui.humanHeart.rect.size * 5f);

        var heart = image.gameObject.AddComponent<HumanHeart>();
        SetFields(heart, ("image", image), ("rest", ui.humanHeart), ("beat", ui.humanHeartBeat), ("dead", ui.humanHeartDead));
        GameObject music = GameObject.Find("LevelMusic");
        if (music != null)
            SetFields(heart, ("music", music.GetComponent<AudioSource>()));
        return heart;
    }

    // The knight's hearts (HeartBar), top left: one per two half hearts of his PlayerHealth, and
    // one for each boss he could beat (hidden till he has).
    static void CreateHeartBar(PlayerController player)
    {
        Canvas canvas = CreateScreenCanvas("Hearts", 10);
        var health = player.GetComponent<PlayerHealth>();
        var hearts = new Object[health.MaxHealth / 2 + PlayerHealth.Bosses.Length];
        for (int i = 0; i < hearts.Length; i++)
        {
            var heart = CreateUIObject($"Heart{i + 1}", canvas.transform).gameObject.AddComponent<Image>();
            heart.sprite = ui.heartFull;
            heart.raycastTarget = false;
            Place(heart.rectTransform, new Vector2(0f, 1f), new Vector2(64f + i * 66f, -60f), ui.heartFull.rect.size * 6f);
            hearts[i] = heart;
        }

        SetFields(canvas.gameObject.AddComponent<HeartBar>(),
            ("health", health), ("hearts", hearts), ("full", ui.heartFull), ("half", ui.heartHalf), ("empty", ui.heartEmpty));
    }

    // World 0's first text boxes, made only when its scene has no Dialogue yet. Each is a
    // DialogueTrigger: walking past its x opens it. Placeholders for the real story.
    static void CreateDefaultDialogue()
    {
        (float x, string[] pages)[] boxes =
        {
            (4f, new[] { "The battle ended days ago.", "The ash still hasn't stopped falling." }),
            (22f, new[] { "Nobody is left to bury the fallen." }),
            (41f, new[] { "The castle gate lies in pieces.", "You walk in anyway." }),
            (60f, new[] { "The great hall is open to the sky now." }),
        };

        Transform dialogue = new GameObject("Dialogue").transform;
        for (int i = 0; i < boxes.Length; i++)
        {
            var box = new GameObject($"TextBox{i + 1}", typeof(BoxCollider2D));
            box.transform.SetParent(dialogue);
            box.transform.position = new Vector2(boxes[i].x, 0f);
            SetFields(box.AddComponent<DialogueTrigger>(), ("pages", boxes[i].pages)); // adding it runs its Reset: the trigger's size
        }
    }

    // World 0's controls tutorial: one prompt at a time in the middle of the screen, its
    // keys pressing down and up until he does it. Each prompt is a child of Tutorial.
    static void CreateMovementTutorial(PlayerController player)
    {
        const float keySize = 112f, keyPixel = 8f; // keys are 14 of their pixels square
        (string name, string caption, string[] keys, string action, float direction)[] steps =
        {
            ("MoveRight", "Move right", new[] { "D", ">" }, "Player/Move", 1f),
            ("MoveLeft", "Move left", new[] { "A", "<" }, "Player/Move", -1f),
            ("Jump", "Jump", new[] { "Space" }, "Player/Jump", 0f),
            ("Attack", "Attack", new[] { "J" }, "Player/Attack", 0f),
        };

        Canvas canvas = CreateScreenCanvas("Tutorial", 15);
        var tutorial = canvas.gameObject.AddComponent<MovementTutorial>();
        var serialized = new SerializedObject(tutorial);
        SerializedProperty stepList = serialized.FindProperty("steps");
        stepList.arraySize = steps.Length;

        for (int i = 0; i < steps.Length; i++)
        {
            RectTransform prompt = CreateUIObject(steps[i].name, canvas.transform);
            Place(prompt, new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), Vector2.zero);

            // The keys side by side (Space is wide), centered.
            float[] widths = steps[i].keys.Select(key => key.Length > 1 ? keySize * 4f : keySize).ToArray();
            const float gap = 32f;
            float x = -(widths.Sum() + gap * (widths.Length - 1)) * 0.5f;
            for (int k = 0; k < widths.Length; k++)
            {
                RectTransform key = CreateUIObject("Key", prompt);
                Place(key, new Vector2(0.5f, 0.5f), new Vector2(x + widths[k] * 0.5f, 0f), new Vector2(widths[k], keySize));
                var image = key.gameObject.AddComponent<Image>();
                image.sprite = ui.keyUp;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = UIPixelMultiplier * 0.5f; // twice the menu's pixels
                image.raycastTarget = false;

                // On the key's face (a pixel up and left of the key's center, with its side
                // showing), plus half a pixel for the letters' trailing space.
                Text label = CreateText(key, "Label", steps[i].keys[k], 56, Palette['k']);
                label.supportRichText = false; // so "<" isn't read as a tag
                Place(label.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-keyPixel * 0.5f, keyPixel), new Vector2(widths[k], keySize));
                x += widths[k] + gap;
            }

            Text caption = CreateText(prompt, "Caption", steps[i].caption, TextLarge, Parchment);
            AddPixelShadow(caption);
            Place(caption.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -keySize * 0.5f - 56f), new Vector2(800f, 60f));

            SerializedProperty step = stepList.GetArrayElementAtIndex(i);
            step.FindPropertyRelative("prompt").objectReferenceValue = prompt.gameObject;
            step.FindPropertyRelative("action").objectReferenceValue = ActionReference(steps[i].action);
            step.FindPropertyRelative("moveDirection").floatValue = steps[i].direction;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();

        SetFields(tutorial,
            ("player", player),
            ("keyUp", ui.keyUp),
            ("keyDown", ui.keyDown),
            ("pressDepth", keyPixel * 2f));
    }

    // The text box itself, at the top of the screen (the knight walks along the bottom).
    static void CreateDialogueBox(PlayerController player)
    {
        Canvas canvas = CreateScreenCanvas("DialogueBox", 20);
        RectTransform box = CreatePanel("Box", canvas.transform, new Vector2(0f, 340f), new Vector2(1500f, 280f));
        box.GetComponent<Image>().sprite = ui.textBox;
        box.gameObject.SetActive(false); // until a text box opens

        Text text = CreateText(box, "Text", "", TextLarge, Color.white, TextAnchor.UpperLeft);
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        Stretch(text.rectTransform);
        text.rectTransform.offsetMin = new Vector2(56f, 40f);
        text.rectTransform.offsetMax = new Vector2(-56f, -48f);

        Text continueMarker = CreateText(box, "Continue", "*", TextLarge, Color.white);
        Place(continueMarker.rectTransform, new Vector2(1f, 0f), new Vector2(-56f, 52f), new Vector2(TextLarge, TextLarge));

        SetFields(canvas.gameObject.AddComponent<DialogueBox>(),
            ("box", box.gameObject),
            ("text", text),
            ("continueMarker", continueMarker.gameObject),
            ("player", player),
            ("advanceActions", new Object[] { ActionReference("Player/Interact"), ActionReference("Player/Jump"), ActionReference("Player/Attack") }));
    }

    // World 0's scenery, in Level 1's style: the battlefield before the gate, the castle's
    // broken gateway at gateX, and its hall beyond, open to the sky.
    static void CreateFallenCastleBackdrop(Transform parent, Art art, float levelEnd, float gateX)
    {
        Transform backdrop = new GameObject("Backdrop").transform;
        backdrop.SetParent(parent);

        var center = new Vector2(levelEnd * 0.5f, 0f);
        TileSprite(SpriteChild("AshSky", backdrop, art.ashSky, Color.white, -100, center, Vector2.one), new Vector2(levelEnd + 4f, art.ashSky.bounds.size.y));
        TileSprite(SpriteChild("Mountains", backdrop, art.mountains, Color.white, -80, center + new Vector2(0f, -0.45f), Vector2.one),
            new Vector2(levelEnd + 4f, art.mountains.bounds.size.y));
        SpriteChild("RuinedCastle", backdrop, art.ruinedCastle, Color.white, -78, new Vector2(20f, -0.2f), new Vector2(-1f, 1f)); // a distant ruin

        // The battlefield. Things on the ground sink their feet into the grass.
        foreach ((bool big, float x) in new[] { (true, 8f), (false, 17f), (true, 29f) })
            SpriteChild("Hill", backdrop, big ? art.levelHillBig : art.levelHillSmall, Color.white, -20, new Vector2(x, -0.3f), Vector2.one);
        foreach (float x in new[] { 6.2f, 22.8f, 35.5f })
            SpriteChild("Bush", backdrop, art.bush, Color.white, -10, new Vector2(x, 0.05f), Vector2.one);
        (Sprite sprite, float x, bool mirrored)[] field =
        {
            (art.palisade, 0.9f, false), (art.sword, 4.6f, false), (art.helmet, 7.4f, false), (art.shield, 10.8f, false),
            (art.sword, 13.5f, false), (art.spear, 16.2f, true), (art.arrows, 18.6f, false), (art.tornBanner, 21f, false),
            (art.wheel, 25.3f, false), (art.sword, 27.4f, true), (art.palisade, 30.6f, false), (art.arrows, 34.2f, true),
            (art.spear, 37.4f, false), (art.helmet, 38.6f, false), (art.rubble, 40.2f, false),
        };
        foreach ((Sprite sprite, float x, bool mirrored) in field)
            SpriteChild(sprite.name, backdrop, sprite, Color.white, -9, new Vector2(x, -0.03f), new Vector2(mirrored ? -1f : 1f, 1f));
        foreach ((float x, float y) in new[] { (13.53f, 0.53f), (21.11f, 1.05f) })
            SpriteChild("Crow", backdrop, art.crow, Color.white, -8, new Vector2(x, y), Vector2.one); // on a sword and the banner

        // The castle: the broken gateway, then the hall, its back wall open to the sky above.
        SpriteChild("GateRuin", backdrop, art.gateRuin, Color.white, -14, new Vector2(gateX, -0.2f), Vector2.one);
        float hallRight = levelEnd + 2f;
        TileSprite(SpriteChild("HallWall", backdrop, art.castleWall, Color.white, -16, new Vector2((gateX + hallRight) * 0.5f, -0.3f), Vector2.one),
            new Vector2(hallRight - gateX, art.castleWall.bounds.size.y));
        foreach (float x in new[] { 52.5f, 63.8f, 73.2f })
            SpriteChild("Tapestry", backdrop, art.tapestry, Color.white, -15, new Vector2(x, 2.5f), Vector2.one);
        (Sprite sprite, float x, bool mirrored, int order)[] hall =
        {
            (art.pillar, 49.5f, false, -12), (art.pillarStump, 54.2f, false, -12), (art.pillar, 58.6f, true, -12), (art.pillar, 67f, false, -12),
            (art.pillarStump, 71.2f, true, -12), (art.pillar, 75.6f, true, -12), (art.fallenColumn, 62f, false, -11), (art.fallenColumn, 78.8f, true, -11),
            (art.rubble, 47.6f, false, -10), (art.rubble, 69.2f, true, -10), (art.sword, 56.2f, false, -9), (art.helmet, 65.1f, true, -9),
            (art.sword, 70.3f, true, -9), (art.shield, 77.5f, false, -9),
        };
        foreach ((Sprite sprite, float x, bool mirrored, int order) in hall)
            SpriteChild(sprite.name, backdrop, sprite, Color.white, order, new Vector2(x, -0.03f), new Vector2(mirrored ? -1f : 1f, 1f));
        SpriteChild("Crow", backdrop, art.crow, Color.white, -8, new Vector2(58.6f, 2.42f), new Vector2(-1f, 1f)); // on a broken pillar

        // Dead campfires with a last wisp of smoke: two on the field, one in the hall.
        foreach (float x in new[] { 14.9f, 32.6f, 60.6f })
        {
            Transform campfire = SpriteChild("DeadCampfire", backdrop, art.deadCampfire, Color.white, -9, new Vector2(x, -0.03f), Vector2.one).transform;
            SpriteChild("Smoke", campfire, art.campfireSmoke, new Color(1f, 1f, 1f, 0.5f), -11, new Vector2(0f, 0.1f), Vector2.one);
        }
    }

    // World 1 (the ash's only level), opening with the ash's sweep and the level's name (see
    // CreateLevelIntro). The territories' stages are BuildStage.
    static void BuildLevel01(Prefabs prefabs, Art art, string sceneName, string title)
    {
        NewScene();

        // Layout, in units: the first floor's surface is at y = 0 and the level runs
        // from x = 0 to x = 74. A full jump is ~2.5 high. Laid out by hand in the
        // editor, then copied here so rebuilds keep it.
        const float levelEnd = 74f;
        Transform level = new GameObject("Level").transform;
        CreateBackdrop(level, art, levelEnd);

        // A long first stretch, pillars over pits, a spike pit crossed on floating
        // platforms, then a lower last stretch to the goal.
        Transform ground = new GameObject("Ground").transform;
        ground.SetParent(level);
        void Block(float left, float right, float top) => Platform(prefabs, ground, left, right, top, top + 3f); // down to y = -3, below the screen
        Block(0f, 32.45f, 0f);
        Platform(prefabs, ground, 22.76f, 24.26f, 1.05f, 0.4f);
        Platform(prefabs, ground, 25.74f, 27.24f, 1.72f, 0.4f);
        Block(33.44f, 35.22f, 0.42f); // pillars
        Block(36.5f, 38.28f, 0.81f);
        Block(39.74f, 46.17f, 0.86f);
        Block(47.51f, 49.29f, 0.86f);
        Block(50.75f, 58.79f, 0.25f); // spike pit
        Platform(prefabs, ground, 51.22f, 52.46f, 1.37f, 0.25f);
        Platform(prefabs, ground, 53.84f, 55.08f, 1.94f, 0.25f);
        Platform(prefabs, ground, 56.37f, 57.61f, 1.29f, 0.25f);
        Block(60.38f, levelEnd, -0.38f);

        // Hazards: a kill trigger under the whole level for the gaps, and a strip of spikes.
        var killZone = new GameObject("KillZone", typeof(BoxCollider2D), typeof(DeathZone));
        killZone.transform.SetParent(level);
        killZone.transform.position = new Vector2(levelEnd * 0.5f, -5f);
        var killCollider = killZone.GetComponent<BoxCollider2D>();
        killCollider.isTrigger = true;
        killCollider.size = new Vector2(levelEnd + 20f, 2f);

        // Spikes along the whole floor of the spike pit: 25 of them.
        GameObject spikes = Spawn(prefabs.spikes, level, new Vector2(54.77f, 0.25f));
        var spikeRenderer = spikes.GetComponent<SpriteRenderer>();
        spikeRenderer.size = new Vector2(8f, 0.32f);
        var spikeTrigger = spikes.GetComponent<BoxCollider2D>();
        spikeTrigger.size = spikeRenderer.size;
        PrefabUtility.RecordPrefabInstancePropertyModifications(spikeRenderer);
        PrefabUtility.RecordPrefabInstancePropertyModifications(spikeTrigger);

        // Checkpoints before the pillars, on the wide platform and after the spike pit.
        // Order must increase along the level.
        Vector2[] checkpoints = { new Vector2(31.9f, 0f), new Vector2(43f, 0.86f), new Vector2(61.6f, -0.38f) };
        for (int i = 0; i < checkpoints.Length; i++)
        {
            GameObject checkpoint = Spawn(prefabs.checkpoint, level, checkpoints[i], $"Checkpoint {i + 1}");
            SetFields(checkpoint.GetComponent<Checkpoint>(), ("order", i + 1));
        }

        Spawn(prefabs.goal, level, new Vector2(72.4f, -0.38f));

        // Enemies: each goes Patrol Distance each way from where it's placed, and touching
        // one costs half a heart. The wraiths float just off the ground, low enough to hit him.
        (GameObject prefab, Vector2 position, float patrol)[] enemies =
        {
            (prefabs.armor, new Vector2(15f, 0f), 3f),
            (prefabs.wraith, new Vector2(29f, 0.15f), 1.5f),
            (prefabs.wraith, new Vector2(65.5f, -0.23f), 2.5f),
            (prefabs.armor, new Vector2(69f, -0.38f), 1.5f),
            (prefabs.skeleton, new Vector2(26.5f, 1.72f), 0.4f), // on the floating platform, shooting down
            (prefabs.skeleton, new Vector2(43f, 0.86f), 1.5f),
        };
        foreach ((GameObject prefab, Vector2 position, float patrol) in enemies)
            SetFields(Spawn(prefab, level, position).GetComponent<Enemy>(), ("patrolDistance", patrol));

        // World 0's closer view (4.6 units tall). The camera can rise to show up to y = 5.6,
        // for the jumps from the highest platforms.
        PlayerController player = CreateLevelBasics(prefabs, level, levelEnd, new Vector2(2f, 0.05f), SceneNames.WorldMap, 4.6f, 5.6f);
        CreateAmbience(SoundBank.Where.Battlefield);
        CreateHeartBar(player);
        CreateLevelIntro(player, title, art.sweepCovers[0], art.sweepGusts[0]);
        SaveScene(sceneName);
    }

    // ---------------------------------------------------------- stages
    //
    // Each territory's stages 1 and 2: a long run (about twice World 1's), laid out stretch
    // by stretch (see Stage and LayOutStage) around the territory's own ground: the forest's
    // bounce mushrooms and crumbling ruins, the ice's sheets of ice and falling icicles, the
    // sky's updrafts and clouds that puff away, the lava's fire geysers and sinking crust.
    // In the territory's look, against its own enemies (TerritoryFoes), with three checkpoints.
    static void BuildStage(Prefabs prefabs, Art art, string sceneName, string title, int territory, int stage)
    {
        NewScene();
        Biome biome = Biomes[territory];
        Transform level = new GameObject("Level").transform;
        Transform ground = new GameObject("Ground").transform;
        ground.SetParent(level);
        var layout = new Stage(prefabs, art, territory, level, ground);
        LayOutStage(layout, biome.key, stage);
        float levelEnd = layout.x;
        CreateBiomeBackdrop(level, biome, levelEnd, art, layout.spots);

        var killZone = new GameObject("KillZone", typeof(BoxCollider2D), typeof(DeathZone)); // under the whole level, for the gaps
        killZone.transform.SetParent(level);
        killZone.transform.position = new Vector2(levelEnd * 0.5f, -5f);
        var killCollider = killZone.GetComponent<BoxCollider2D>();
        killCollider.isTrigger = true;
        killCollider.size = new Vector2(levelEnd + 20f, 2f);

        for (int i = 0; i < layout.checkpoints.Count; i++)
            SetFields(Spawn(prefabs.checkpoint, level, layout.checkpoints[i], $"Checkpoint {i + 1}").GetComponent<Checkpoint>(), ("order", i + 1));
        Spawn(prefabs.goal, level, new Vector2(levelEnd - 1.6f, layout.y));

        // The territory's enemies: the wraiths float their bob's height above the ground, plus a
        // little. The forest's Stone Hurlers are its own; skeleton archers (S) are everywhere.
        var foes = TerritoryFoes[territory];
        foreach ((char kind, Vector2 at, float patrol) in layout.foes)
        {
            if (kind == 'H' || kind == 'S')
            {
                SetFields(Spawn(kind == 'H' ? prefabs.hurler : prefabs.skeleton, level, at, kind == 'H' ? "Stone Hurler" : "Skeleton Archer").GetComponent<Enemy>(),
                    ("patrolDistance", patrol));
                continue;
            }
            bool wraith = kind == 'W';
            Sprite[] frames = wraith ? art.foeWraiths[territory] : art.foeArmors[territory];
            GameObject foe = Spawn(wraith ? prefabs.wraith : prefabs.armor, level, at + new Vector2(0f, wraith ? foes.wraithBob + 0.05f : 0f), wraith ? foes.wraith : foes.armor);
            SetFields(foe.GetComponent<SpriteRenderer>(), ("m_Sprite", frames[0]));
            Enemy enemy = foe.GetComponent<Enemy>();
            (_, Sprite[] attack, Sprite[] walk) = SplitEnemy(frames, wraith ? WraithAttackFolder : ArmorAttackFolder);
            SetFields(enemy, ("patrolDistance", patrol), ("attackFrames", attack), ("walkFrames", walk));
            if (wraith)
                SetFields(enemy, ("bobHeight", foes.wraithBob));
            SetFields(enemy, FoeStats(biome.key, wraith));
        }

        // World 0's closer view; the camera can rise to show him on the highest ground.
        PlayerController player = CreateLevelBasics(prefabs, level, levelEnd, new Vector2(2f, layout.startTop + 0.05f), SceneNames.WorldMap, 4.6f, Mathf.Max(5.6f, layout.highest + 3.7f));
        CreateAmbience((SoundBank.Where)territory); // Where's first places are the territories'
        UseMusic(TerritoryMusic[territory].stages);
        SetFields(player, ("surface", (int)TerritoryFooting[territory]));
        CreateHeartBar(player);
        UseBiome(biome, ground);
        foreach (GameObject block in layout.iceLooks) // after UseBiome, which gives all the ground the territory's
        {
            var renderer = block.GetComponent<SpriteRenderer>();
            renderer.sprite = art.arenaFloors[2];
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }

        // The lava's rising lava (see RisingLava): its wavy top, and the lava below, in front
        // of the ground it floods. He starts, respawns and finishes above it.
        if (layout.flood >= 0f)
        {
            if (layout.startTop < layout.flood + 0.4f || layout.y < layout.flood + 0.4f)
                throw new System.Exception($"Stage {sceneName}: he starts or finishes under the rising lava.");
            var lava = new GameObject("Lava").AddComponent<RisingLava>();
            lava.transform.SetParent(level);
            lava.transform.position = new Vector2(levelEnd * 0.5f, -1.4f);
            float width = levelEnd + 20f;
            TileSprite(SpriteChild("Top", lava.transform, art.lavaPool, Color.white, 25, new Vector2(0f, -0.33f), Vector2.one), new Vector2(width, art.lavaPool.bounds.size.y));
            TileSprite(SpriteChild("Below", lava.transform, art.lavaBody, Color.white, 24, new Vector2(0f, -0.3f), Vector2.one), new Vector2(width, 8f));
            SetFields(lava, ("player", player), ("highY", layout.flood), ("bubbles", art.flames));
        }
        CreateLevelIntro(player, title, art.sweepCovers[territory], art.sweepGusts[territory]);
        SaveScene(sceneName);
    }

    // Each territory's own enemies (MapWorlds order; the ash's are the originals): their
    // names, the colors the armor and the wraith are recolored in (dark, middle, light, see
    // Recolor), and how high the wraith bobs.
    static readonly (string armor, string wraith, Color32[] armorRamp, Color32[] wraithRamp, float wraithBob)[] TerritoryFoes =
    {
        default,
        ("Moss Armor", "Thorn Wraith", new[] { Rgb(18, 32, 20), Rgb(70, 104, 58), Rgb(186, 214, 132) }, new[] { Rgb(14, 28, 18), Rgb(52, 110, 64), Rgb(200, 240, 120) }, 0.1f),
        ("Frost Armor", "Frost Wraith", new[] { Rgb(24, 40, 74), Rgb(104, 150, 200), Rgb(232, 246, 255) }, new[] { Rgb(30, 44, 80), Rgb(120, 170, 220), Rgb(240, 250, 255) }, 0.15f),
        ("Gilded Armor", "Storm Wraith", new[] { Rgb(70, 62, 50), Rgb(206, 200, 186), Rgb(250, 224, 120) }, new[] { Rgb(40, 44, 70), Rgb(150, 160, 190), Rgb(255, 232, 90) }, 0.3f),
        ("Magma Armor", "Ember Wraith", new[] { Rgb(22, 10, 10), Rgb(120, 36, 22), Rgb(255, 176, 60) }, new[] { Rgb(30, 10, 10), Rgb(170, 50, 24), Rgb(255, 210, 90) }, 0.1f),
    };

    // What's different about each territory's enemies.
    static (string, object)[] FoeStats(string territory, bool wraith) => (territory, wraith) switch
    {
        ("Forest", false) => new (string, object)[] { ("health", 4f), ("speed", 0.6f) },          // overgrown: tougher, slower
        ("Forest", true) => new (string, object)[] { ("speed", 1.6f) },                           // quick through the undergrowth
        ("Ice", false) => new (string, object)[] { ("speed", 1.2f), ("attackCooldown", 0.9f) },   // skates, and swings again sooner
        ("Ice", true) => new (string, object)[] { ("projectileSpeed", 10f) },                     // flies at him faster, on the cold air
        ("Air", false) => new (string, object)[] { ("health", 2f), ("speed", 1.1f) },             // light: quicker, but two hits
        ("Air", true) => new (string, object)[] { ("speed", 1.6f) },                              // rides the wind, high and fast
        ("Lava", false) => new (string, object)[] { ("immuneToFire", true), ("damage", 2) },      // fire can't hurt it, and it hits for a whole heart
        _ => new (string, object)[] { ("immuneToFire", true), ("speed", 1.4f) },                  // the lava's wraith
    };

    // The farthest he can get across, landing `rise` higher than he took off (lower if
    // negative), at full speed (PlayerController: Move Speed 4.5, Gravity Scale 5.5, Fall
    // Gravity Multiplier 1.6), with a quarter of it to spare: off a jump (Jump Height 2.6) or
    // a mushroom's bounce (`height`). -1 if it's too high. FallReach: falling out of an
    // updraft, `drop` below it (not too near its top, where he bobs).
    const float JumpHeight = 2.6f, StageGravity = 9.81f * 5.5f, BounceSpeed = 22f, UpdraftSpeed = 4f;
    const float PadInset = 0.7f, CrumbleLength = 1.5f;
    static readonly float BounceHeight = BounceSpeed * BounceSpeed / (2f * StageGravity);

    static float JumpReach(float rise, float height = JumpHeight)
    {
        if (rise > height - 0.8f)
            return -1f;
        return 0.75f * 4.5f * (Mathf.Sqrt(2f * height / StageGravity) + Mathf.Sqrt(2f * (height - rise) / (StageGravity * 1.6f)));
    }

    static float FallReach(float drop) => drop < 0.6f ? -1f : 0.75f * 4.5f * Mathf.Sqrt(2f * drop / (StageGravity * 1.6f));

    // A stage laid out from left to right, one stretch after another from where he last stood
    // (x, the right end of that ground, at height y): solid ground, floating ledges, spikes to
    // cross on ledges, checkpoints, and the territories' own pieces. Each stretch's enemies
    // are spread along it, each patrolling its share (A an armor, W a wraith). Every way on
    // is checked against JumpReach and FallReach, so a layout he couldn't get through stops
    // the build.
    class Stage
    {
        readonly Prefabs prefabs;
        readonly Art art;
        readonly int territory;
        readonly Transform level, ground;
        public float x, y, highest;
        float spikesEnd = -1f;   // where the spikes being crossed end: the next ground starts there
        float lastLeft;          // the left end of the ground he last stood on
        GameObject lastGround;   // and that ground
        bool bounce, airborne, thrown; // the next stretch is reached off a mushroom, out of an updraft, or thrown by a gust
        float caveLeft = -1f, caveCeiling; // the ice cave he's in, if any: where it began, and its ceiling
        float dryFrom;           // the lava's: where the last ground safe from the rising lava ended
        const float MaxDryRun = 7.5f; // as far as he can get, fighting a little, between the lava's rises
        public float startTop, flood = -1f; // the first ground's height; how high the lava rises (the lava's), or none
        public readonly List<Vector2> spots = new List<Vector2>();       // open ground for the backdrop's trees, shrubs and ruins
        public readonly List<(char kind, Vector2 at, float patrol)> foes = new List<(char, Vector2, float)>();
        public readonly List<Vector2> checkpoints = new List<Vector2>();
        public readonly List<GameObject> iceLooks = new List<GameObject>(); // the ice's sheets and cave ceilings

        public Stage(Prefabs prefabs, Art art, int territory, Transform level, Transform ground) =>
            (this.prefabs, this.art, this.territory, this.level, this.ground) = (prefabs, art, territory, level, ground);

        // Solid ground, `gap` after the last (a pit), down to below the screen.
        public Stage Floor(float gap, float length, float top, string foes = "") => Stand(gap, length, top, foes, true);

        // A floating ledge.
        public Stage Ledge(float gap, float length, float top, string foes = "") => Stand(gap, length, top, foes, false);

        // A ledge that gives way under him (see Crumbler): the forest's stone slab, the sky's cloud, the lava's crust.
        public Stage Crumble(float gap, float top)
        {
            float left = x + gap;
            Stand(gap, CrumbleLength, top, "", false, crumbling: true);
            var slab = new GameObject("Crumbling", typeof(BoxCollider2D), typeof(Crumbler)) { layer = LayerMask.NameToLayer(GroundLayer) };
            slab.transform.SetParent(level);
            slab.transform.position = new Vector2(left + CrumbleLength * 0.5f, top);
            var solid = slab.GetComponent<BoxCollider2D>();
            solid.size = new Vector2(CrumbleLength, 0.25f);
            solid.offset = new Vector2(0f, -0.125f);
            GameObject look = SpriteChild("Look", slab.transform, art.crumblingLedges[territory], Color.white, 8, Vector2.zero, Vector2.one);
            SetFields(slab.GetComponent<Crumbler>(), ("sprite", look.GetComponent<SpriteRenderer>()),
                ("kind", (int)(territory == 3 ? Crumbler.Kind.Cloud : territory == 4 ? Crumbler.Kind.Crust : Crumbler.Kind.Slab)));
            return this;
        }

        // Low ground covered in spikes, from here on for `length`: lay ledges across it.
        public Stage Spikes(float length, float top)
        {
            Platform(prefabs, ground, x, x + length, top, top + 3f);
            spikesEnd = x + length;
            GameObject spikes = Spawn(prefabs.spikes, level, new Vector2(x + length * 0.5f, top));
            var renderer = spikes.GetComponent<SpriteRenderer>();
            renderer.size = new Vector2(length, 0.32f);
            var trigger = spikes.GetComponent<BoxCollider2D>();
            trigger.size = renderer.size;
            if (Territories[territory] == "Lava") // the lava's pits are full of lava
            {
                renderer.sprite = art.lavaPool;
                renderer.size = new Vector2(length, art.lavaPool.bounds.size.y);
            }
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            PrefabUtility.RecordPrefabInstancePropertyModifications(trigger);
            return this;
        }

        // Near the end of the ground he's on (above the rising lava, if there is any).
        public Stage Checkpoint()
        {
            if (flood >= 0f && y < flood + 0.4f)
                throw new System.Exception($"Stage: a checkpoint at x = {x:F2} is under the rising lava.");
            checkpoints.Add(new Vector2(x - Mathf.Min(2.2f, (x - lastLeft) * 0.5f), y)); // clear of a gust or mushroom at the end
            return this;
        }

        // The lava rises this high every few seconds (see RisingLava): ground he can wait on
        // must be safely above it, and never too far apart (MaxDryRun).
        public Stage Flood(float top)
        {
            flood = top;
            return this;
        }

        // Into an ice cave: a ceiling `height` above the ground he's on, until EndCave, with
        // the cave's dark ice behind. Its icicles hang from the ceiling.
        public Stage Cave(float height)
        {
            (caveLeft, caveCeiling) = (x, y + height);
            return this;
        }

        public Stage EndCave()
        {
            iceLooks.Add(Platform(prefabs, ground, caveLeft, x, caveCeiling + 6f, 6f)); // the ice overhead
            TileSprite(SpriteChild("CaveWall", level, art.caveWall, Color.white, -8, new Vector2((caveLeft + x) * 0.5f, caveCeiling), Vector2.one),
                new Vector2(x - caveLeft, caveCeiling + 4f));
            caveLeft = -1f;
            return this;
        }

        // A gust at the end of the ground he's on that throws him in an arc `gap` across, onto
        // ground at `top`, `length` long, landing 1.5 in among these enemies (see Launcher).
        public Stage Gust(float gap, float length, float top, string foes)
        {
            float from = x - PadInset - 0.55f, to = x + gap + 1.5f; // he steps into it at its left edge
            float apex = Mathf.Max(y, top) - y + 1.5f, up = Mathf.Sqrt(2f * StageGravity * apex);
            float time = up / StageGravity + Mathf.Sqrt(2f * (apex - (top - y)) / (StageGravity * 1.6f));
            var course = new Vector2((to - from) / time, up);

            var gust = new GameObject("Gust", typeof(BoxCollider2D), typeof(Launcher));
            gust.transform.SetParent(level);
            gust.transform.position = new Vector2(x - PadInset, y);
            var trigger = gust.GetComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.size = new Vector2(0.8f, 3f); // too tall to jump over
            trigger.offset = new Vector2(0f, 1.5f);
            SetFields(gust.GetComponent<Launcher>(), ("throwVelocity", course));
            Wind(gust.transform, new Vector2(0f, 1.5f), new Vector2(0.8f, 3f), 0.2f, Vector3.up * 0.1f, 0.8f, 0.6f, course.normalized * 4f, course.normalized * 6f, 12f);

            thrown = true;
            return Stand(gap, length, top, foes, true);
        }

        // Wind seen: a faint column `size` big, and streaks rushing along it from `from`.
        void Wind(Transform parent, Vector2 column, Vector2 size, float alpha, Vector3 from, float width, float lifetime, Vector2 slowest, Vector2 fastest, float rate)
        {
            Vector2 streak = art.windStreak.bounds.size;
            SpriteChild("Column", parent, art.windStreak, new Color(0.85f, 0.92f, 1f, alpha), -5, column, new Vector2(size.x / streak.x, size.y / streak.y));
            CreateAsh(parent, from, width, lifetime, "Wind", new Color32(255, 255, 255, 200), new Color32(220, 232, 255, 140), slowest, fastest,
                new Vector2(0.025f, 0.04f), rate, null, -4);
            var streaks = parent.Find("Wind").GetComponent<ParticleSystemRenderer>();
            streaks.renderMode = ParticleSystemRenderMode.Stretch; // drawn as streaks along their speed
            streaks.velocityScale = 0.08f;
        }

        // A mushroom near the end of the ground he's on: running over it bounces him up high
        // (BounceHeight), up a wall or across a gap no jump could make (see Launcher).
        public Stage Mushroom()
        {
            var pad = new GameObject("Mushroom", typeof(BoxCollider2D), typeof(Launcher));
            pad.transform.SetParent(level);
            pad.transform.position = new Vector2(x - PadInset, y);
            var trigger = pad.GetComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.size = new Vector2(0.8f, 0.3f);
            trigger.offset = new Vector2(0f, 0.55f);
            GameObject cap = SpriteChild("Cap", pad.transform, art.mushroom, Color.white, 9, Vector2.zero, Vector2.one);
            SetFields(pad.GetComponent<Launcher>(), ("speed", BounceSpeed), ("squash", cap.transform));
            bounce = true;
            return this;
        }

        // An updraft over a gap `width` wide that carries him up to `top` and lets him drift
        // across (see Launcher), with these wraiths riding it.
        public Stage Updraft(float width, float top, string foes = "")
        {
            var draft = new GameObject("Updraft", typeof(BoxCollider2D), typeof(Launcher));
            draft.transform.SetParent(level);
            draft.transform.position = new Vector2(x + width * 0.5f, (top - 4f) * 0.5f); // from below the screen up to top
            var trigger = draft.GetComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.size = new Vector2(width, top + 4f);
            SetFields(draft.GetComponent<Launcher>(), ("speed", UpdraftSpeed));
            Wind(draft.transform, Vector2.zero, new Vector2(width, top + 4f), 0.12f, new Vector3(0f, -1.2f - draft.transform.position.y, 0f), width, (top + 0.6f) / 5f,
                new Vector2(-0.05f, 4.5f), new Vector2(0.05f, 6f), 2.5f);

            float share = width / Mathf.Max(1, foes.Length);
            for (int i = 0; i < foes.Length; i++)
                this.foes.Add(('W', new Vector2(x + (i + 0.5f) * share, top - 1f), Mathf.Clamp(share * 0.5f - 1f, 0.3f, 2.5f)));
            (x, y, highest, airborne) = (x + width, top, Mathf.Max(highest, top), true);
            return this;
        }

        // The ground he's on is ice: he slides (see Slippery).
        public Stage Ice()
        {
            SetFields(lastGround.AddComponent<Slippery>(), ("traction", 0.1f));
            iceLooks.Add(lastGround);
            return this;
        }

        // Icicles over the ground he's on, hanging from a ledge out of reach, that fall as he comes near (see Dropper).
        public Stage Icicles(int count)
        {
            float hang = caveLeft >= 0f ? caveCeiling : y + 3.4f; // from the cave's ceiling, or a ledge out of reach
            if (caveLeft < 0f)
            {
                var overhang = Platform(prefabs, ground, lastLeft + 1f, x - 1f, hang + 0.3f, 0.3f).GetComponent<BoxCollider2D>();
                overhang.enabled = false; // never in his way
                PrefabUtility.RecordPrefabInstancePropertyModifications(overhang);
            }
            for (int i = 0; i < count; i++)
            {
                float at = lastLeft + 1.5f + (i + 0.5f) * (x - lastLeft - 3f) / count;
                GameObject icicle = SpriteChild("Icicle", level, art.icicle, Color.white, 9, new Vector2(at, hang), Vector2.one);
                icicle.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
                var hurt = icicle.AddComponent<BoxCollider2D>();
                hurt.isTrigger = true;
                hurt.size = new Vector2(0.2f, 0.5f);
                hurt.offset = new Vector2(0f, -0.3f);
                SetFields(icicle.AddComponent<Dropper>(), ("groundY", y), ("shards", art.iceShards));
            }
            return this;
        }

        // Fire geysers along the ground he's on, taking turns (see Geyser).
        public Stage Geysers(int count)
        {
            for (int i = 0; i < count; i++)
            {
                var vent = new GameObject("Geyser", typeof(BoxCollider2D), typeof(Geyser));
                vent.transform.SetParent(level);
                vent.transform.position = new Vector2(lastLeft + (i + 1f) * (x - lastLeft) / (count + 1f), y);
                var column = vent.GetComponent<BoxCollider2D>();
                column.isTrigger = true;
                column.size = new Vector2(0.6f, 2.6f);
                column.offset = new Vector2(0f, 1.3f);
                SpriteChild("Vent", vent.transform, art.vent, Color.white, 21, Vector2.zero, Vector2.one); // over the ground's grass
                SetFields(vent.GetComponent<Geyser>(), ("phase", i * 1.1f), ("flames", art.flames));
            }
            return this;
        }

        Stage Stand(float gap, float length, float top, string foes, bool solid, bool crumbling = false)
        {
            float rise = top - y;
            float reach = thrown ? float.MaxValue // the gust's course lands him here
                        : airborne ? FallReach(-rise) : bounce ? JumpReach(rise, BounceHeight) - PadInset : JumpReach(rise);
            if (x > 0f && gap > reach) // (the first ground he starts on)
                throw new System.Exception($"Stage: he can't get {gap:F2} across and {rise:F2} up at x = {x:F2}" +
                                           (bounce ? " off the mushroom." : airborne ? " out of the updraft." : "."));
            (bounce, airborne, thrown) = (false, false, false);

            float left = x + gap, right = left + length;
            if (caveLeft >= 0f && top > caveCeiling - 3.5f + 0.01f)
                throw new System.Exception($"Stage: the ground at x = {left:F2} is too near the cave's ceiling to jump.");
            if (flood >= 0f && !crumbling && top >= flood + 0.4f) // safe from the rising lava
            {
                if (left - dryFrom > MaxDryRun)
                    throw new System.Exception($"Stage: {left - dryFrom:F2} units under the rising lava from x = {dryFrom:F2}: too far to cross between its rises.");
                dryFrom = right;
            }
            if (x == 0f)
                startTop = top;
            if (solid && spikesEnd >= 0f)
            {
                if (Mathf.Abs(left - spikesEnd) > 0.01f)
                    throw new System.Exception($"Stage: the ground after the spikes starts at x = {left:F2}, but they end at {spikesEnd:F2}.");
                spikesEnd = -1f;
            }
            if (!crumbling)
                lastGround = Platform(prefabs, ground, left, right, top, solid ? top + 3f : 0.3f);
            if (solid && caveLeft < 0f)
            {
                for (float spot = left + 1.2f; spot <= right - 1.2f; spot += 3.3f)
                    spots.Add(new Vector2(spot, top));
            }
            float share = length / Mathf.Max(1, foes.Length);
            for (int i = 0; i < foes.Length; i++)
                this.foes.Add((foes[i], new Vector2(left + (i + 0.5f) * share, top), Mathf.Clamp(share * 0.5f - 0.6f, 0.3f, 2.5f)));
            (lastLeft, x, y, highest) = (left, right, top, Mathf.Max(highest, top));
            return this;
        }
    }

    // What each territory's ground sounds like under his feet (MapWorlds order).
    static readonly PlayerController.Surface[] TerritoryFooting =
    {
        PlayerController.Surface.Stone, PlayerController.Surface.Grass, PlayerController.Surface.Ice, PlayerController.Surface.Cloud, PlayerController.Surface.Lava,
    };

    // Each territory's two stages, around its own ground. Forest: bounce mushrooms up ruin
    // walls where Stone Hurlers (H) throw boulders down, crumbling slabs across pits and
    // thorns. Ice: sliding sheets of ice, icicles falling as he passes, and into ice caves
    // hung with them. Air: updrafts across the open sky, gusts that throw him onto islands
    // full of enemies, clouds that puff away. Lava: the lava rises every 5 seconds over the low
    // ground, so he runs from rock to rock between its rises; crust sinking into its pools.
    static void LayOutStage(Stage s, string territory, int stage)
    {
        switch (territory + stage)
        {
            case "Forest0":
                s.Floor(0f, 14f, 0f)
                 .Floor(0f, 8f, 0.5f, "A").Mushroom()
                 .Floor(0f, 7f, 3.4f, "H") // up the ruin's wall, where a hurler waits
                 .Crumble(1.3f, 3.2f).Crumble(1.4f, 2.8f).Crumble(1.4f, 2.4f)
                 .Floor(1.4f, 10f, 1.4f, "AHS").Checkpoint()
                 .Floor(1.3f, 2f, 2f).Floor(1.3f, 2f, 1.2f).Floor(1.3f, 2f, 2.2f)
                 .Floor(1.3f, 9f, 0.6f, "A").Mushroom()
                 .Floor(0f, 4f, 4f, "H")
                 .Crumble(1.3f, 3.6f).Crumble(1.4f, 3.2f).Crumble(1.4f, 2.8f)
                 .Floor(1.4f, 12f, 1.8f, "WH").Checkpoint()
                 .Spikes(9f, 0f).Crumble(1.3f, 1.6f).Crumble(1.3f, 2f).Crumble(1.3f, 1.6f)
                 .Floor(0.6f, 14f, 0.4f, "AWH").Checkpoint()
                 .Floor(0f, 6f, 1f).Mushroom()
                 .Floor(0f, 8f, 4f, "H")
                 .Floor(1.5f, 12f, 1f, "ASW")
                 .Floor(0f, 10f, 0.4f);
                break;
            case "Forest1":
                s.Floor(0f, 12f, 0f)
                 .Floor(0f, 6f, 0.6f, "A").Mushroom()
                 .Floor(0f, 6f, 3.6f, "H")
                 .Crumble(1.3f, 3.6f).Crumble(1.4f, 3.2f).Crumble(1.4f, 2.8f).Crumble(1.4f, 2.4f)
                 .Floor(1.4f, 10f, 1.6f, "WH").Checkpoint()
                 .Spikes(10f, 0.2f).Crumble(1.3f, 1.4f).Crumble(1.3f, 2f).Crumble(1.3f, 1.6f)
                 .Floor(1.6f, 12f, 0.6f, "AWA").Mushroom()
                 .Floor(0f, 3f, 4.2f, "H")
                 .Crumble(1.4f, 3.8f).Crumble(1.4f, 3.4f)
                 .Floor(1.4f, 10f, 2.4f, "WSA").Checkpoint()
                 .Floor(1.3f, 2f, 1.8f).Floor(1.3f, 2f, 2.6f, "H").Floor(1.3f, 2f, 1.6f)
                 .Floor(1.3f, 12f, 0.4f, "AWH").Checkpoint()
                 .Floor(0f, 6f, 1f, "A").Mushroom()
                 .Floor(0f, 6f, 4.2f, "H")
                 .Floor(1.5f, 12f, 1.2f, "WSAH")
                 .Floor(0f, 8f, 0.4f);
                break;
            case "Ice0":
                s.Floor(0f, 14f, 0f)
                 .Floor(1.4f, 12f, 0f, "A").Icicles(3)
                 .Floor(1.4f, 14f, 0.4f, "WA").Ice()
                 .Floor(1.5f, 2.5f, 0.8f).Floor(1.5f, 2.5f, 0.2f)
                 .Floor(1.5f, 6f, 0.4f, "A").Checkpoint()
                 .Cave(3.5f) // into the ice cave
                 .Floor(0f, 14f, 0.4f, "W").Ice().Icicles(4)
                 .Floor(1.4f, 3f, 0.4f).Floor(1.4f, 12f, 0f, "AW").Icicles(4)
                 .EndCave()
                 .Spikes(7f, -0.3f).Ledge(1.3f, 1.6f, 1f).Ledge(1.4f, 1.6f, 1.4f)
                 .Floor(1.1f, 16f, 0.3f, "WASW").Ice().Checkpoint()
                 .Floor(1.5f, 6f, 0.6f, "AS")
                 .Cave(3.5f)
                 .Floor(0f, 12f, 0.6f, "W").Icicles(4)
                 .Floor(1.4f, 12f, 0.2f, "AW").Ice().Icicles(3)
                 .EndCave().Checkpoint()
                 .Floor(1.5f, 2f, 0.6f)
                 .Floor(1.5f, 12f, 0f, "W").Icicles(3);
                break;
            case "Ice1":
                s.Floor(0f, 12f, 0f)
                 .Floor(0f, 6f, 0.8f, "A").Floor(0f, 8f, 1.6f).Icicles(2)
                 .Ledge(1.4f, 1.5f, 2.5f).Floor(1.4f, 12f, 1.8f, "WA").Ice().Checkpoint()
                 .Spikes(9f, 0f).Ledge(1.3f, 1.3f, 1.6f).Ledge(1.4f, 1.3f, 2.2f).Ledge(1.4f, 1.3f, 1.5f)
                 .Floor(1f, 6f, 0.8f, "A")
                 .Cave(3.5f)
                 .Floor(0f, 10f, 0.8f, "W").Icicles(3)
                 .Floor(1.4f, 2f, 0.4f).Floor(1.4f, 2f, 0.8f).Floor(1.4f, 12f, 0.2f, "WAW").Ice().Icicles(4)
                 .EndCave().Checkpoint()
                 .Floor(1.5f, 2f, 1.6f).Floor(1.5f, 2f, 2.3f)
                 .Floor(1.5f, 10f, 1.2f, "ASW").Ice()
                 .Floor(1.5f, 2f, 0.4f).Floor(1.5f, 8f, 0f, "A")
                 .Cave(3.5f)
                 .Floor(0f, 8f, 0f, "W").Icicles(3)
                 .Floor(1.4f, 2f, 0f).Floor(1.4f, 2f, -0.3f).Floor(1.4f, 12f, 0f, "AWA").Ice().Icicles(4)
                 .EndCave().Checkpoint()
                 .Floor(0f, 6f, 0.7f).Floor(1.4f, 2f, 1.4f).Floor(1.4f, 12f, 0.5f, "SA").Icicles(2);
                break;
            case "Air0":
                s.Floor(0f, 14f, 0f)
                 .Floor(1.5f, 6f, 0.4f, "W")
                 .Updraft(7f, 3.2f)
                 .Floor(0.3f, 8f, 1.6f, "A").Checkpoint()
                 .Gust(8f, 9f, 2.2f, "WAW") // thrown onto their island
                 .Crumble(1.4f, 2.6f).Crumble(1.4f, 2f).Crumble(1.4f, 1.4f)
                 .Floor(1.4f, 8f, 0.6f, "W")
                 .Updraft(9f, 3.6f, "W")
                 .Floor(0.3f, 6f, 2f, "AS").Checkpoint()
                 .Gust(10f, 10f, 1f, "AWA")
                 .Crumble(1.4f, 1.6f).Crumble(1.4f, 2.2f)
                 .Floor(1.4f, 6f, 0.8f, "W")
                 .Updraft(6f, 2.8f).Floor(0.3f, 3f, 1.4f).Updraft(6f, 3.4f)
                 .Floor(0.3f, 6f, 1f, "A").Checkpoint()
                 .Gust(9f, 14f, 1.8f, "WASW");
                break;
            case "Air1":
                s.Floor(0f, 12f, 0f)
                 .Updraft(8f, 3f)
                 .Floor(0.3f, 6f, 1.6f, "W")
                 .Gust(9f, 8f, 2.6f, "WA").Checkpoint()
                 .Crumble(1.4f, 2.2f).Crumble(1.4f, 2.8f).Crumble(1.4f, 3.4f)
                 .Floor(1.4f, 4f, 2.4f, "S")
                 .Updraft(10f, 4.4f, "W")
                 .Floor(0.3f, 4f, 2.8f)
                 .Gust(11f, 10f, 1.2f, "ASWA").Checkpoint()
                 .Crumble(1.4f, 2.2f).Crumble(1.4f, 1.6f).Crumble(1.4f, 1f)
                 .Floor(1.4f, 4f, 0.2f)
                 .Updraft(7f, 3.2f).Floor(0.3f, 2f, 2.2f).Updraft(7f, 3.8f, "W").Floor(0.3f, 3f, 2.6f)
                 .Gust(10f, 10f, 1.4f, "WAW").Checkpoint()
                 .Crumble(1.4f, 2f).Crumble(1.4f, 2.6f).Crumble(1.4f, 2f)
                 .Floor(1.4f, 4f, 0.8f)
                 .Gust(9f, 14f, 1.6f, "WAWA");
                break;
            case "Lava0":
                s.Flood(1.2f)
                 .Floor(0f, 5f, 1.7f) // a rock to start on
                 .Floor(0f, 6f, 0f, "A").Floor(0f, 3f, 1.7f)
                 .Floor(0f, 6f, 0f, "W").Floor(0f, 4f, 1.7f).Checkpoint()
                 .Spikes(7f, -0.4f).Crumble(1.3f, 1.4f).Crumble(1.3f, 1.8f).Floor(1.4f, 3f, 2f)
                 .Floor(0f, 6f, 0f, "AW").Floor(0f, 3f, 1.7f)
                 .Floor(0f, 6f, 0.3f, "A").Floor(0f, 4f, 1.9f, "WS")
                 .Floor(1.4f, 2f, 2.6f).Floor(1.4f, 2f, 1.8f).Checkpoint()
                 .Floor(0f, 6f, 0f, "WA").Floor(0f, 3f, 1.7f)
                 .Spikes(7f, -0.4f).Crumble(1.3f, 1.2f).Crumble(1.3f, 1.6f).Floor(1.4f, 4f, 2.2f, "AS")
                 .Floor(0f, 6f, 0.2f, "W").Floor(0f, 3f, 1.7f)
                 .Floor(0f, 6f, 0f, "AW").Floor(0f, 4f, 1.7f).Checkpoint()
                 .Floor(0f, 6f, 0.3f, "A").Floor(0f, 3f, 1.9f)
                 .Floor(1.4f, 2f, 2.4f).Floor(1.4f, 5.5f, 0f, "W").Floor(0f, 3f, 1.7f)
                 .Floor(0f, 6f, 0f, "A").Floor(0f, 8f, 1.7f);
                break;
            case "Lava1":
                s.Flood(1.2f)
                 .Floor(0f, 5f, 1.7f)
                 .Floor(0f, 6f, 0f, "AW").Floor(0f, 3f, 1.7f)
                 .Spikes(7f, -0.4f).Crumble(1.3f, 1.6f).Crumble(1.3f, 1.2f).Floor(1.4f, 3f, 1.9f).Checkpoint()
                 .Floor(0f, 6f, 0.2f, "A").Geysers(1).Floor(0f, 2f, 1.8f)
                 .Floor(1.4f, 2f, 2.6f).Floor(1.4f, 3f, 1.8f, "A")
                 .Floor(0f, 6f, 0f, "WAW").Floor(0f, 3f, 1.7f).Checkpoint()
                 .Spikes(7f, -0.4f).Crumble(1.3f, 1.4f).Crumble(1.3f, 1.8f).Floor(1.4f, 3f, 2.2f, "WS")
                 .Floor(0f, 6f, 0.3f, "AA").Geysers(1).Floor(0f, 3f, 1.9f)
                 .Floor(0f, 6f, 0f, "WA").Floor(0f, 3f, 1.7f).Checkpoint()
                 .Floor(1.4f, 2f, 2.4f).Floor(1.4f, 2f, 3f).Floor(1.4f, 4f, 2.4f, "AS")
                 .Spikes(7f, 0f).Crumble(1.3f, 1.8f).Crumble(1.3f, 2.2f).Floor(1.4f, 3f, 2f)
                 .Floor(0f, 6f, 0f, "AWA").Floor(0f, 3f, 1.7f)
                 .Floor(0f, 6f, 0f, "A").Floor(0f, 3f, 1.7f)
                 .Floor(0f, 6f, 0.2f, "WA").Floor(0f, 8f, 1.8f);
                break;
            default:
                throw new System.Exception($"No stage {stage + 1} laid out for {territory}.");
        }
    }

    // Each territory's boss fight, in a hall of its castle: a short arena closed in at both
    // ends, with a ledge on either side to get above the boss (see CreateArenaBackdrop for
    // the look). The ice's floor is slippery. Its boss (BossSprites: the forest's earth golem,
    // the ice's yeti, the sky's harpy and the lava's phoenix hovering) fights in its own ways
    // (see BossMoves), a whole heart a hit. Beating it clears the level. He starts outside the castle (OutsideLeft to OutsideRight),
    // walks up to its shut doors at GateX and strikes them to go in (see BossGate).
    const float ArenaEnd = 12f, OutsideLeft = -34f, OutsideRight = -21f, GateX = -23.5f;

    static void BuildBossArena(Prefabs prefabs, Art art, string sceneName, string title, int territory)
    {
        NewScene();
        Biome biome = Biomes[territory];

        Transform level = new GameObject("Level").transform;
        Transform ground = new GameObject("Ground").transform;
        ground.SetParent(level);
        Platform(prefabs, ground, 0f, ArenaEnd, 0f, 3f);
        Platform(prefabs, ground, 1.8f, 3.4f, 1.9f, 0.3f);
        Platform(prefabs, ground, 8.6f, 10.2f, 1.9f, 0.3f);
        CreateArenaBackdrop(level, art, biome, territory);
        Transform outsideGround = new GameObject("OutsideGround").transform;
        outsideGround.SetParent(level);
        Platform(prefabs, outsideGround, OutsideLeft, OutsideRight + 1f, 0f, 3f); // on under the castle, for the opening's wide shot
        Wall(level, "OutsideLeftWall", new Vector2(OutsideLeft - 0.5f, 4.5f), new Vector2(1f, 15f));
        Wall(level, "CastleFrontWall", new Vector2(OutsideRight + 0.5f, 4.5f), new Vector2(1f, 15f));
        CreateCastleOutside(level, art, biome, territory);

        const float viewHeight = 4.6f;
        PlayerController player = CreateLevelBasics(prefabs, level, ArenaEnd, new Vector2(OutsideLeft + 1.5f, 0.05f), SceneNames.WorldMap, viewHeight);
        CreateAmbience(SoundBank.Where.Castle);
        UseMusic(TerritoryMusic[territory].boss);
        SetFields(player, ("surface", (int)TerritoryFooting[territory])); // outside; the castle's floor once he's in (see BossGate)
        Camera camera = Camera.main;
        var follow = camera.GetComponent<CameraFollow>();
        var floorCorner = new Vector2(0f, -viewHeight / 6f); // the floor a sixth of the way up the screen, as in CreateLevelBasics
        SetFields(follow, ("onlyScrollForward", false), // he can turn back
            ("boundsMin", new Vector2(OutsideLeft, floorCorner.y)), ("boundsMax", new Vector2(OutsideRight, floorCorner.y + viewHeight)));
        CreateHeartBar(player);
        UseBiome(biome, outsideGround);

        var gate = new GameObject("CastleDoors", typeof(BoxCollider2D)).AddComponent<BossGate>();
        gate.transform.SetParent(level);
        gate.transform.position = new Vector2(GateX, 1.15f);
        var doors = gate.GetComponent<BoxCollider2D>();
        doors.isTrigger = true; // he walks in front of them; only his sword finds them
        doors.size = new Vector2(1.47f, 2.3f);
        SetFields(gate, ("player", player), ("cameraFollow", follow),
            ("arenaStart", new Vector2(1.5f, 0.05f)), ("arenaCorner", floorCorner), ("arenaWidth", ArenaEnd),
            ("arenaHeight", 6.33f - floorCorner.y)); // the halls' walls end at 6.37: 16:9 shows the whole arena, 16:10 pans a little

        Sprite floor = art.arenaFloors[territory];
        foreach (SpriteRenderer block in ground.GetComponentsInChildren<SpriteRenderer>())
        {
            block.sprite = floor;
            PrefabUtility.RecordPrefabInstancePropertyModifications(block);
        }
        if (biome.key == "Ice")
        {
            foreach (Transform block in ground)
                block.gameObject.AddComponent<Slippery>(); // he slides
        }

        // Its ground most of the arena's floor (2.25 to 11.25), the golem slow, the rest quicker.
        GameObject boss = Spawn(prefabs.bosses[territory], level, new Vector2(6.75f, BossFlies[territory] ? 0.35f : 0f), "Boss");
        SetFields(boss.GetComponent<Enemy>(),
            ("isBoss", true), ("health", 10f), ("damage", 2), ("patrolDistance", 4.5f), ("speed", territory == 1 ? 1.1f : 1.6f), ("immuneToFire", biome.key == "Ice"),
            ("keepAway", BossFlies[territory] ? 4.5f : 2.4f), // (about 2 units wide: well clear of him)
            ("attackRange", 1.7f), ("attackCooldown", 1.4f), ("strikeOffset", new Vector2(0.9f, 0.8f)), ("strikeSize", new Vector2(1.6f, 1.4f)),
            ("finisher", CreateBossFinisher(art, territory)));
        CreateDialogueBox(player);
        SetFields(gate, ("boss", boss.GetComponent<Enemy>()), ("words", BossWords[territory]));

        CreateLevelIntro(player, title, art.sweepCovers[territory], art.sweepGusts[territory]);
        SaveScene(sceneName);
    }

    // What's said as he comes in, before each castle's fight (MapWorlds order; the boss's lines in red).
    static readonly string[][] BossWords =
    {
        null,
        new[] { DialogueBox.Boss + "You should not be here", "Sorry" },                                  // the golem
        new[] { DialogueBox.Boss + "How?", "What do you mean?", DialogueBox.Boss + "You shouldn't be alive" }, // the yeti
        new[] { DialogueBox.Boss + "... I don't have time for this", "...?" },                         // the harpy
        new[] { DialogueBox.Boss + "Squawk?", DialogueBox.Boss + "Who the hell are you?", "Uhhhh" },    // the phoenix
    };

    // The color that glows in the boss finisher's slash, and the element that erupts along
    // it, by territory (MapWorlds order): the forest's green leaves, the ice's blue crystals,
    // the sky's yellow lightning, the lava's red flames.
    static readonly Color32[] FinisherColors = { Rgb(255, 255, 255), Rgb(80, 220, 90), Rgb(70, 150, 255), Rgb(255, 214, 60), Rgb(232, 52, 36) };
    static readonly BossFinisher.Element[] FinisherElements =
        { BossFinisher.Element.Fire, BossFinisher.Element.Leaves, BossFinisher.Element.Ice, BossFinisher.Element.Lightning, BossFinisher.Element.Fire };

    // The boss finisher (see BossFinisher): its screen cover and the three slash layers, each
    // filling in from the left, and its element. Over everything but the scene fades.
    static BossFinisher CreateBossFinisher(Art art, int territory)
    {
        Canvas canvas = CreateScreenCanvas("Finisher", 950);
        Image Layer(string name, Sprite sprite, Color color)
        {
            RectTransform layer = CreateUIObject(name, canvas.transform);
            Stretch(layer);
            var image = layer.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            if (sprite != null)
            {
                image.type = Image.Type.Filled;
                image.fillMethod = Image.FillMethod.Horizontal;
                image.fillOrigin = (int)Image.OriginHorizontal.Left;
            }
            layer.gameObject.SetActive(false);
            return image;
        }

        // Each element's sprites, how many along the slash, and how big their pixels are
        // (the flames and bolts bigger than the slash's own, so they read at a glance).
        BossFinisher.Element element = FinisherElements[territory];
        (Sprite[] bits, int count, float pixel) = element switch
        {
            BossFinisher.Element.Ice => (art.iceShards, 18, 5f),
            BossFinisher.Element.Lightning => (art.bolts, 14, 6f),
            BossFinisher.Element.Leaves => (art.leaves, 40, 4f),
            _ => (art.flames, 24, 7f),
        };
        var finisher = canvas.gameObject.AddComponent<BossFinisher>();
        SetFields(finisher,
            ("screen", Layer("Screen", null, Color.black)),
            ("slash", Layer("Slash", art.slash, Color.white)),
            ("glow", Layer("Glow", art.slashGlow, (Color)FinisherColors[territory])),
            ("core", Layer("Core", art.slashCore, Color.white)),
            ("element", (int)element),
            ("effectSprites", bits),
            ("slashFrom", new Vector2(SlashFrom.x / SlashCanvas.x, SlashFrom.y / SlashCanvas.y)),
            ("slashTo", new Vector2(SlashTo.x / SlashCanvas.x, SlashTo.y / SlashCanvas.y)),
            ("effectCount", count),
            ("effectPixel", pixel));
        return finisher;
    }

    // A boss arena's look: inside the territory's castle, its land seen through the hall's
    // windows. The lava: a smoky sky, a lake of lava far below with smoke rising off it, and
    // smoke drifting in. The ice: ice peaks and snowy mountains. The sky: nothing but blue,
    // the sun and clouds, its light slanting in. The forest: a stronghold falling apart, its
    // walls broken open to the jungle, stones and dust falling.
    static void CreateArenaBackdrop(Transform parent, Art art, Biome biome, int territory)
    {
        Transform backdrop = new GameObject(biome.key + "Arena").transform;
        backdrop.SetParent(parent);
        float middle = ArenaEnd * 0.5f, width = ArenaEnd + 16f; // past both walls, for the opening's wide shot

        void Strip(string name, Sprite sprite, int order, float y, float heightScale = 1f, Color? tint = null) =>
            TileSprite(SpriteChild(name, backdrop, sprite, tint ?? Color.white, order, new Vector2(middle, y), new Vector2(1f, heightScale)),
                new Vector2(width, sprite.bounds.size.y));
        void Sky(Sprite sky)
        {
            Strip("Sky", sky, -100, 0f);
            Strip("SkyBelow", sky, -100, 0f, -1f);
        }
        void Place(string name, Sprite sprite, int order, float x, float y, float scale = 1f, Color? tint = null) =>
            SpriteChild(name, backdrop, sprite, tint ?? Color.white, order, new Vector2(x, y), Vector2.one * scale);
        void Hall() => Strip("HallWall", art.arenaWalls[territory], -16, -0.3f);

        switch (biome.key)
        {
            case "Lava":
                Sky(art.lavaArenaSky);
                Strip("Mountains", biome.mountains, -80, -0.45f);
                foreach (float x in new[] { 2f, 5.4f, 11.2f })
                    Place("SmokePlume", art.smokePlume, -78, x, 0.5f, 1.4f, new Color(0.3f, 0.26f, 0.26f, 0.8f));
                Strip("LavaLake", art.lavaSea, -74, 0.3f, 1.6f); // far below the hall, out to the horizon
                Strip("Glow", art.lavaGlow, -73, 0.7f, 0.6f);
                Strip("Smoke", art.smokeHaze, -72, 1.7f, 1.3f);
                CreateAsh(backdrop, new Vector3(middle, 0f, 0f), width, 14f, "RisingSmoke", new Color32(70, 58, 58, 150), new Color32(40, 34, 36, 120),
                    new Vector2(0.05f, 0.12f), new Vector2(0.25f, 0.35f), new Vector2(0.6f, 1.4f), 0.18f, art.smokePuff, -71);
                Hall();
                CreateAsh(backdrop, new Vector3(middle, 0.2f, 0f), width, 12f, "SmokeInFront", new Color32(60, 52, 52, 60), new Color32(40, 36, 36, 40),
                    new Vector2(0.05f, 0.05f), new Vector2(0.3f, 0.2f), new Vector2(0.8f, 1.6f), 0.1f, art.smokePuff, 15);
                break;

            case "Ice":
                Sky(biome.sky);
                Strip("Mountains", biome.mountains, -80, -0.45f);
                Strip("IcePeaks", art.icePeaks, -74, -0.25f);
                Hall();
                break;

            case "Air":
                Sky(art.skyArenaSky);
                Place("Sun", art.sun, -95, 3.2f, 3.3f);
                Strip("CloudBank", biome.mountains, -85, -1.3f);
                foreach ((bool big, float x, float y) in new[] { (true, 1.5f, 0.1f), (false, 4.6f, 0.4f), (true, 8.2f, 0f), (false, 11.4f, 0.35f) })
                    Place("Cloud", big ? biome.hillBig : biome.hillSmall, -70, x, y, 0.9f); // drifting by below the windows
                Hall();
                Place("LightRays", art.lightRays, -15, 3.2f, 3.3f, 1.4f); // slanting in through the windows
                break;

            case "Forest":
                Sky(biome.sky);
                Strip("Mountains", biome.mountains, -80, -0.45f);
                foreach (float x in new[] { 3.8f, 7.9f })
                    Place("Tree", biome.tree, -40, x, -0.03f); // the jungle, seen through the breaches
                var moss = new Color(0.8f, 0.92f, 0.82f);
                foreach ((float left, float right) in new[] { (-4f, 3.1f), (4.6f, 7.1f), (8.7f, 16f) }) // the walls, broken open between
                    TileSprite(SpriteChild("HallWall", backdrop, art.castleWall, moss, -16, new Vector2((left + right) * 0.5f, -0.3f), Vector2.one),
                        new Vector2(right - left, art.castleWall.bounds.size.y));
                Place("Tapestry", art.tapestry, -15, 1.6f, 2.8f);
                Place("Tapestry", art.tapestry, -15, 10.4f, 2.8f);
                Place("Pillar", biome.pillar, -14, 0.9f, -0.03f);
                Place("Pillar", biome.pillar, -14, 11.2f, -0.03f);
                Place("PillarStump", biome.pillarStump, -14, 6f, -0.03f);
                Place("FallenColumn", biome.fallenColumn, -12, 4.3f, -0.03f);
                Place("Rubble", art.rubble, -12, 9.3f, 0f);
                Place("Rubble", art.rubble, -12, 2.6f, 0f);
                CreateAsh(backdrop, new Vector3(middle, 3.9f, 0f), width, 4f, "FallingStones", new Color32(128, 122, 112, 255), new Color32(82, 78, 72, 255),
                    new Vector2(-0.1f, -3f), new Vector2(0.1f, -1.6f), new Vector2(0.03f, 0.07f), 0.5f);
                CreateAsh(backdrop, new Vector3(middle, 3.9f, 0f), width, 14f, "Dust", new Color32(150, 140, 120, 160), new Color32(110, 100, 90, 120),
                    new Vector2(-0.05f, -0.25f), new Vector2(0.15f, -0.1f));
                break;
        }
    }

    // Outside a boss's castle: its territory's sky, mountains, hills, a shrub and trees, and
    // the castle's front with its doors shut at GateX.
    static void CreateCastleOutside(Transform parent, Art art, Biome biome, int territory)
    {
        Transform outside = new GameObject("Outside").transform;
        outside.SetParent(parent);
        float middle = (OutsideLeft + OutsideRight) * 0.5f, width = OutsideRight - OutsideLeft + 12f; // past both ends, for the opening's wide shot
        foreach ((string name, Sprite sprite, int order, float y, float flip) in new[] { ("Sky", biome.sky, -100, 0f, 1f), ("SkyBelow", biome.sky, -100, 0f, -1f), ("Mountains", biome.mountains, -80, -0.45f, 1f) })
            TileSprite(SpriteChild(name, outside, sprite, Color.white, order, new Vector2(middle, y), new Vector2(1f, flip)), new Vector2(width, sprite.bounds.size.y));
        SpriteChild("Hill", outside, biome.hillBig, Color.white, -20, new Vector2(OutsideLeft + 3f, -0.21f), Vector2.one * 1.29f);
        SpriteChild("Hill", outside, biome.hillSmall, Color.white, -20, new Vector2(OutsideLeft + 8.6f, -0.26f), new Vector2(1.43f, 1.32f));
        SpriteChild("Shrub", outside, biome.shrub, Color.white, -10, new Vector2(OutsideLeft + 4.2f, 0.08f), Vector2.one * 1.1f);
        if (biome.tree != null)
        {
            foreach (float x in new[] { 1.2f, 6.9f })
                SpriteChild("Tree", outside, biome.tree, Color.white, -9, new Vector2(OutsideLeft + x, -0.03f), Vector2.one);
        }
        SpriteChild("CastleFront", outside, art.castleFronts[territory], Color.white, -14, new Vector2(GateX, -0.3f), Vector2.one);
    }

    // Puts a level in a territory's look: its ground, sky color and weather in place of the
    // falling ash (its backdrop is already built).
    static void UseBiome(Biome biome, Transform ground)
    {
        Camera camera = Camera.main;
        Object.DestroyImmediate(camera.transform.Find("Ash").gameObject);
        bool rising = biome.airFastest.y > 0f; // embers rise from below the view
        CreateAsh(camera.transform, new Vector3(0f, rising ? -2.6f : 3.6f, 10f), 14f, 22f,
            biome.key + "Air", biome.airLight, biome.airDark, biome.airSlowest, biome.airFastest);

        foreach (SpriteRenderer block in ground.GetComponentsInChildren<SpriteRenderer>())
        {
            block.sprite = biome.ground;
            PrefabUtility.RecordPrefabInstancePropertyModifications(block);
        }
        camera.backgroundColor = biome.skyTop;
    }

    // A level's opening (see LevelIntro): its territory's sweep over the screen, and the
    // level's name. Over everything but the scene fades.
    static void CreateLevelIntro(PlayerController player, string title, Sprite coverSprite, Sprite gustSprite)
    {
        Camera camera = Camera.main;
        Canvas canvas = CreateScreenCanvas("Intro", 900);

        // Both layers hang off the screen's right edge at the screen's full height. They stay
        // switched off until the game starts, so they don't cover the Game view while editing.
        RectTransform Layer(string name, Sprite sprite)
        {
            RectTransform layer = CreateUIObject(name, canvas.transform);
            layer.anchorMin = new Vector2(1f, 0f);
            layer.anchorMax = new Vector2(1f, 1f);
            layer.pivot = new Vector2(1f, 0.5f);
            layer.sizeDelta = new Vector2(sprite.rect.width * SweepPixel, 0f);
            var image = layer.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            layer.gameObject.SetActive(false);
            return layer;
        }
        RectTransform cover = Layer("Cover", coverSprite), gust = Layer("Gust", gustSprite);

        Text name = CreateText(canvas.transform, "Name", title, 105, Parchment);
        AddPixelShadow(name);
        Place(name.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 160f), new Vector2(1800f, 160f));
        name.gameObject.SetActive(false);

        SetFields(canvas.gameObject.AddComponent<LevelIntro>(),
            ("cover", cover),
            ("gust", gust),
            ("levelCamera", camera),
            ("follow", camera.GetComponent<CameraFollow>()),
            ("title", name),
            ("player", player));
    }

    // What every side-scrolling level shares: invisible walls at both ends, the camera
    // with falling ash, the knight, the HUD and the LevelManager. The view is viewHeight
    // units tall at every resolution. The camera's bounds run from x = 0 to levelEnd and
    // are exactly one view tall, so its height never changes.
    // A ceiling above the view's top lets the camera rise, but only as far as it takes to keep
    // his head in view: on the floor, and in jumps from it, it stays put.
    static PlayerController CreateLevelBasics(Prefabs prefabs, Transform level, float levelEnd, Vector2 start, string nextScene, float viewHeight, float ceiling = 0f)
    {
        Wall(level, "LeftWall", new Vector2(-0.5f, 4.5f), new Vector2(1f, 15f));
        Wall(level, "RightWall", new Vector2(levelEnd + 0.5f, 4.5f), new Vector2(1f, 15f));

        Camera camera = CreateCamera(Palette[')']); // the ash sky's darkest grey
        // (No Pixel Perfect Camera here: at 1080p it could only show 5.4 or 10.8 units.)
        camera.orthographicSize = viewHeight * 0.5f;
        CreateAsh(camera.transform, new Vector3(0f, 3.6f, 10f), 14f, 22f); // above the view; z 10 is in front of the camera
        CreateGlobalLight();
        Spawn(prefabs.sceneLoader, null, Vector2.zero);
        CreateMusic("LevelMusic", LevelMusicPath);

        GameObject player = Spawn(prefabs.player, null, start);

        var follow = camera.gameObject.AddComponent<CameraFollow>();
        SetFields(follow,
            ("target", player.transform),
            ("lookAheadDistance", 0f),
            ("onlyScrollForward", true),
            ("offset", new Vector2(0f, 1.25f - viewHeight * 0.5f)), // his head (0.83 tall) at least 0.4 below the top
            ("boundsMin", new Vector2(0f, -viewHeight / 6f)), // the floor sits a sixth of the way up the screen
            ("boundsMax", new Vector2(levelEnd, Mathf.Max(viewHeight * 5f / 6f, ceiling))));

        // HUD: the "Level Complete!" message and a small hint.
        Canvas hud = CreateScreenCanvas("HUD", 10);
        Text complete = CreateText(hud.transform, "LevelComplete", "Level Complete!", TextHuge, Parchment);
        AddPixelShadow(complete);
        Place(complete.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(1400f, 100f));
        complete.gameObject.SetActive(false); // shown by LevelManager when the goal is reached

        Text hint = CreateText(hud.transform, "Hint", "Esc: Main Menu", TextSmall, Parchment, TextAnchor.LowerLeft);
        AddPixelShadow(hint);
        Place(hint.rectTransform, Vector2.zero, new Vector2(230f, 40f), new Vector2(400f, 40f));

        var manager = new GameObject("LevelManager").AddComponent<LevelManager>();
        SetFields(manager,
            ("player", player.GetComponent<PlayerController>()),
            ("deathPoof", prefabs.deathPoof), ("slash", prefabs.slash), ("slashEdge", prefabs.slashEdge),
            ("levelCompleteMessage", complete.gameObject),
            ("backAction", ActionReference("Player/Back")),
            ("nextScene", nextScene));
        CreatePowerMeter(player.GetComponent<PlayerPowers>());
        return player.GetComponent<PlayerController>();
    }

    // His powers' meter in the top-right corner (see PowerMeter), and the screen-wide tint
    // the ultimates flash. The meter's colors are the bosses' finishers', by power.
    static void CreatePowerMeter(PlayerPowers powers)
    {
        Canvas canvas = CreateScreenCanvas("Power", 11);
        RectTransform tint = CreateUIObject("Tint", canvas.transform);
        Stretch(tint);
        var tintImage = tint.gameObject.AddComponent<Image>();
        tintImage.raycastTarget = false;
        tint.gameObject.SetActive(false);

        RectTransform root = CreateUIObject("Meter", canvas.transform);
        Place(root, new Vector2(1f, 1f), new Vector2(-230f, -60f), new Vector2(380f, 90f));
        RectTransform bar = CreatePanel("Bar", root, new Vector2(0f, -18f), new Vector2(380f, 44f));
        RectTransform fill = CreateUIObject("Fill", bar);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = Vector2.one;
        fill.offsetMin = new Vector2(12f, 12f); // inside the frame's border
        fill.offsetMax = new Vector2(-12f, -12f);
        RectTransform track = CreateUIObject("Track", fill); // the fill stretches within this
        Stretch(track);
        var fillImage = track.gameObject.AddComponent<Image>();
        fillImage.raycastTarget = false;
        Text label = CreateText(root, "Label", "", TextSmall, Parchment, TextAnchor.MiddleRight);
        AddPixelShadow(label);
        Place(label.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(380f, 30f));
        root.gameObject.SetActive(false);

        SetFields(canvas.gameObject.AddComponent<PowerMeter>(),
            ("powers", powers),
            ("root", root.gameObject),
            ("fill", fillImage),
            ("label", label),
            ("colors", new[] { 4, 2, 3, 1 }.Select(territory => (Color)FinisherColors[territory]).ToArray()));
        SetFields(powers, ("screenTint", tintImage));
    }

    // The grey aftermath of a war, behind the level: an ash-choked sky, far mountains,
    // smoking castle ruins, burnt hills and bushes, and a battlefield of dropped weapons,
    // dead campfires and crows, in the knight's style. Below the mountains' foot nothing
    // sits behind the pits, so they read as drops.
    // Where World 1's hills and bushes stand. Big hills are 3.2
    // units wide, small ones 1.92, before scaling; their bases sit just under the floor.
    // Bushes sit half sunk into the ground.
    static readonly (bool big, Vector2 position, Vector2 scale)[] LevelHills =
    {
        (true, new Vector2(6.68f, -0.21f), new Vector2(1.29f, 1.29f)),
        (false, new Vector2(14.42f, -0.26f), new Vector2(1.43f, 1.32f)),
        (false, new Vector2(62.58f, -0.68f), Vector2.one),
        (true, new Vector2(67.17f, -0.68f), Vector2.one),
        (false, new Vector2(72.38f, -0.68f), Vector2.one),
    };

    static readonly (Vector2 position, Vector2 scale)[] LevelBushes =
    {
        (new Vector2(7.55f, 0.2f), new Vector2(1.29f, 1.29f)),
        (new Vector2(14.87f, 0.08f), new Vector2(1.08f, 1.05f)),
        (new Vector2(70.58f, -0.38f), Vector2.one),
    };

    static void CreateBackdrop(Transform parent, Art art, float levelEnd)
    {
        Transform backdrop = new GameObject("Backdrop").transform;
        backdrop.SetParent(parent);

        // The sky: grey haze at floor height fading up to near black (a flipped copy fades
        // down the pits). Above it is the camera's own color.
        var center = new Vector2(levelEnd * 0.5f, 0f);
        var skySize = new Vector2(levelEnd + 4f, art.ashSky.bounds.size.y);
        TileSprite(SpriteChild("AshSky", backdrop, art.ashSky, Color.white, -100, center, Vector2.one), skySize);
        TileSprite(SpriteChild("AshSkyBelow", backdrop, art.ashSky, Color.white, -100, center, new Vector2(1f, -1f)), skySize);
        TileSprite(SpriteChild("Mountains", backdrop, art.mountains, Color.white, -80, center + new Vector2(0f, -0.45f), Vector2.one),
            new Vector2(levelEnd + 4f, art.mountains.bounds.size.y));

        // Two castle ruins in the distance (the second one mirrored), still smoking.
        foreach ((float x, float facing) in new[] { (22f, 1f), (52f, -1f) })
        {
            Transform castle = SpriteChild("RuinedCastle", backdrop, art.ruinedCastle, Color.white, -78, new Vector2(x, -0.2f), new Vector2(facing, 1f)).transform;
            SpriteChild("SmokePlume", castle, art.smokePlume, new Color(1f, 1f, 1f, 0.45f), -79, RuinPoint(RuinSmoke[1]), Vector2.one);
            SpriteChild("SmokeWisp", castle, art.campfireSmoke, new Color(1f, 1f, 1f, 0.6f), -79, RuinPoint(RuinSmoke[0]), Vector2.one);
        }

        foreach ((bool big, Vector2 position, Vector2 scale) in LevelHills)
            SpriteChild("Hill", backdrop, big ? art.levelHillBig : art.levelHillSmall, Color.white, -20, position, scale);
        foreach ((Vector2 position, Vector2 scale) in LevelBushes)
            SpriteChild("Bush", backdrop, art.bush, Color.white, -10, position, scale);

        // The battlefield: swords standing like grave markers, spears and arrows still in the
        // ground, broken shields and wheels, torn banners. Their feet sink into the grass.
        (Sprite sprite, float x, float groundY, bool mirrored)[] debris =
        {
            (art.sword, 3.5f, 0f, false), (art.shield, 11.2f, 0f, false), (art.spear, 12.6f, 0f, true), (art.tornBanner, 17.6f, 0f, false),
            (art.arrows, 20.3f, 0f, false), (art.wheel, 24.9f, 0f, false), (art.sword, 26.1f, 0f, true), (art.arrows, 30.2f, 0f, true),
            (art.sword, 34.3f, 0.42f, false), (art.spear, 37.4f, 0.81f, false), (art.shield, 40.6f, 0.86f, true), (art.sword, 45.7f, 0.86f, true),
            (art.tornBanner, 48.4f, 0.86f, true), (art.sword, 62.9f, -0.38f, false), (art.arrows, 66.3f, -0.38f, false),
            (art.wheel, 68.4f, -0.38f, true), (art.spear, 69.6f, -0.38f, false),
        };
        foreach ((Sprite sprite, float x, float groundY, bool mirrored) in debris)
            SpriteChild(sprite.name, backdrop, sprite, Color.white, -9, new Vector2(x, groundY - 0.03f), new Vector2(mirrored ? -1f : 1f, 1f));

        // More of the aftermath: broken palisades, fallen helmets, and dead campfires with a
        // last wisp of smoke.
        (Sprite sprite, float x, float groundY)[] remains =
        {
            (art.palisade, 0.9f, 0f), (art.palisade, 19f, 0f), (art.palisade, 60.9f, -0.38f),
            (art.helmet, 8.6f, 0f), (art.helmet, 27.6f, 0f), (art.helmet, 34.85f, 0.42f), (art.helmet, 63.5f, -0.38f),
        };
        foreach ((Sprite sprite, float x, float groundY) in remains)
            SpriteChild(sprite.name, backdrop, sprite, Color.white, -9, new Vector2(x, groundY - 0.03f), Vector2.one);
        foreach (Vector2 position in new[] { new Vector2(5.6f, 0f), new Vector2(22f, 0f), new Vector2(42.3f, 0.86f), new Vector2(67.3f, -0.38f) })
        {
            Transform campfire = SpriteChild("DeadCampfire", backdrop, art.deadCampfire, Color.white, -9, position - new Vector2(0f, 0.03f), Vector2.one).transform;
            SpriteChild("Smoke", campfire, art.campfireSmoke, new Color(1f, 1f, 1f, 0.5f), -11, new Vector2(0f, 0.1f), Vector2.one);
        }

        // Crows perched on a sword, a wheel and the banners' crossbars (feet positions).
        foreach ((float x, float y, bool facingLeft) in new[] { (3.53f, 0.53f, false), (17.71f, 1.08f, true), (24.9f, 0.48f, false), (48.29f, 1.93f, false) })
            SpriteChild("Crow", backdrop, art.crow, Color.white, -8, new Vector2(x, y), new Vector2(facingLeft ? -1f : 1f, 1f));

        // Rubble from the fallen walls.
        foreach (Vector2 position in new[] { new Vector2(9.5f, 0f), new Vector2(28.5f, 0f), new Vector2(44.5f, 0.86f), new Vector2(64.5f, -0.38f) })
            SpriteChild("Rubble", backdrop, art.rubble, Color.white, -12, position, Vector2.one);
    }

    // A territory's backdrop for a stage: its sky, mountains and hills, and on the stage's
    // open ground (spots) by turns a tree, a shrub and one of its ruins (if it has them).
    static void CreateBiomeBackdrop(Transform parent, Biome biome, float levelEnd, Art art, List<Vector2> spots)
    {
        Transform backdrop = new GameObject(biome.key + "Backdrop").transform;
        backdrop.SetParent(parent);

        var center = new Vector2(levelEnd * 0.5f, 0f);
        var skySize = new Vector2(levelEnd + 4f, biome.sky.bounds.size.y);
        TileSprite(SpriteChild("Sky", backdrop, biome.sky, Color.white, -100, center, Vector2.one), skySize);
        TileSprite(SpriteChild("SkyBelow", backdrop, biome.sky, Color.white, -100, center, new Vector2(1f, -1f)), skySize);
        TileSprite(SpriteChild("Mountains", backdrop, biome.mountains, Color.white, -80, center + new Vector2(0f, -0.45f), Vector2.one),
            new Vector2(levelEnd + 4f, biome.mountains.bounds.size.y));

        for (int i = 0; 7.7f * i + 6.7f < levelEnd; i++)
        {
            bool big = i % 2 == 0;
            SpriteChild("Hill", backdrop, big ? biome.hillBig : biome.hillSmall, Color.white, -20,
                new Vector2(7.7f * i + 6.7f, big ? -0.21f : -0.26f), big ? Vector2.one * 1.29f : new Vector2(1.43f, 1.32f));
        }
        Sprite[] ruins = biome.pillar != null ? new[] { biome.pillar, biome.pillarStump, biome.fallenColumn } : null;
        for (int i = 0; i < spots.Count; i++)
        {
            Vector2 spot = spots[i] - new Vector2(0f, 0.03f); // sunk into the grass
            if (i % 3 == 0 && biome.tree != null)
                SpriteChild("Tree", backdrop, biome.tree, Color.white, -9, spot, Vector2.one);
            else if (i % 3 == 1)
                SpriteChild("Shrub", backdrop, biome.shrub, Color.white, -10, spot + new Vector2(0f, 0.11f), Vector2.one * 1.1f);
            else if (ruins != null)
                SpriteChild("Ruin", backdrop, ruins[i / 3 % 3], Color.white, -12, spot, Vector2.one);
        }
        if (biome.farRuin.HasValue)
        {
            // The ash's ruined castles in the distance (the second one mirrored), overgrown.
            foreach ((float x, float facing) in new[] { (levelEnd * 0.3f, 1f), (levelEnd * 0.7f, -1f) })
                SpriteChild("RuinedCastle", backdrop, art.ruinedCastle, biome.farRuin.Value, -78, new Vector2(x, -0.2f), new Vector2(facing, 1f));
        }
    }

    // Ash falling slowly from the sky, drifting with the wind, from a strip `width` units
    // wide at localPosition. Each flake stays where it was born, so with the emitter on the
    // camera they scroll with the world. Flakes last `lifetime` seconds at most.
    // The territories use it too, with their own name, colors and velocities (see Biome).
    // The arenas also give it bigger sizes (smallest, largest), a rate (per unit of width,
    // each second), a sprite to draw instead of a square, and their own sorting order.
    static void CreateAsh(Transform parent, Vector3 localPosition, float width, float lifetime,
                          string name = "Ash", Color32? light = null, Color32? dark = null, Vector2? slowest = null, Vector2? fastest = null,
                          Vector2? sizes = null, float rate = 0.85f, Sprite sprite = null, int sortingOrder = 15)
    {
        const string spriteUnlitMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";
        var ash = new GameObject(name).AddComponent<ParticleSystem>();
        ash.transform.SetParent(parent, false);
        ash.transform.localPosition = localPosition;

        ParticleSystem.MainModule main = ash.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.65f, lifetime);
        main.startSpeed = 0f;
        Vector2 size = sizes ?? new Vector2(0.015f, 0.03f);
        main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.startColor = new ParticleSystem.MinMaxGradient(light ?? Palette[','], dark ?? Palette['&']);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.prewarm = true; // already falling when the level starts
        main.maxParticles = 400;

        ParticleSystem.EmissionModule emission = ash.emission;
        emission.rateOverTime = width * rate;

        ParticleSystem.ShapeModule shape = ash.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(width, 0.1f, 0.1f);

        ParticleSystem.VelocityOverLifetimeModule velocity = ash.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        Vector2 min = slowest ?? new Vector2(0.05f, -0.45f), max = fastest ?? new Vector2(0.3f, -0.25f);
        velocity.x = new ParticleSystem.MinMaxCurve(min.x, max.x);
        velocity.y = new ParticleSystem.MinMaxCurve(min.y, max.y);
        velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);

        var fadeInAndOut = new Gradient();
        fadeInAndOut.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(1f, 0.85f), new GradientAlphaKey(0f, 1f) });
        ParticleSystem.ColorOverLifetimeModule color = ash.colorOverLifetime;
        color.enabled = true;
        color.color = fadeInAndOut;

        var renderer = ash.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(spriteUnlitMaterialPath);
        renderer.sortingOrder = sortingOrder; // 15: in front of the knight; flakes vanish behind the ground's grass
        if (sprite != null)
        {
            ParticleSystem.TextureSheetAnimationModule sheet = ash.textureSheetAnimation;
            sheet.enabled = true;
            sheet.mode = ParticleSystemAnimationMode.Sprites;
            sheet.AddSprite(sprite);
        }
    }

    static void BuildWorldMap(Prefabs prefabs, Art art)
    {
        NewScene();

        // Load this after NewScene: opening a scene unloads assets that nothing in it uses,
        // so a copy loaded earlier could already be gone and would save as a missing reference.
        var worldData = AssetDatabase.LoadAssetAtPath<WorldMapData>(WorldDataPath);
        MapArt mapArt = DrawMapArt();

        Camera camera = CreateCamera(MapOcean);
        AddPixelPerfectCamera(camera, 640, 360); // closer than the title screen, so it's about him: 3x at 1080p
        camera.gameObject.AddComponent<Physics2DRaycaster>(); // lets the mouse hover/click world spots
        CreateGlobalLight();
        Spawn(prefabs.sceneLoader, null, Vector2.zero);
        CreateMusic("WorldMapMusic", WorldMapMusicPath);
        CreateAmbience(SoundBank.Where.Map);

        Transform map = new GameObject("Map").transform;

        // Ocean everywhere (bigger windows see more of it), the island on top.
        GameObject ocean = SpriteChild("Ocean", map, mapArt.ocean, Color.white, -110, Vector2.zero, Vector2.one);
        TileSprite(ocean, new Vector2(30.72f, 20.48f));
        SpriteChild("Island", map, mapArt.island, Color.white, -100, Vector2.zero, Vector2.one);
        CreateCoastCollider(map);

        Vector2[] islets =
        {
            new Vector2(-4.45f, 1.6f), new Vector2(-4.5f, -0.6f), new Vector2(-2.6f, 2.45f), new Vector2(2.4f, 2.45f),
            new Vector2(4.45f, 1.9f), new Vector2(4.5f, 0.2f), new Vector2(4.3f, -1.5f), new Vector2(2.8f, -2.45f), new Vector2(-0.9f, -2.5f),
        };
        foreach (Vector2 position in islets)
            SpriteChild("Islet", map, mapArt.islet, Color.white, 0, position * MapScale, Vector2.one);

        // Ash still drifting down over the burnt center (about 4.8 x 3.3 units), from its top edge.
        CreateAsh(map, new Vector3(0f, 1.6f, 0f), 4.8f, 9f);

        var levels = MapLevels().ToList();
        int levelCount = levels.Count;
        if (worldData.worlds.Count != levelCount)
            Debug.LogWarning($"ProjectBuilder: WorldMapData has {worldData.worlds.Count} levels but the map has {levelCount} spots.");

        // Each territory's landmark, which blocks the player at its base.
        Transform worlds = new GameObject("Worlds").transform;
        worlds.SetParent(map);
        var castles = new Object[MapWorlds.Length];
        for (int i = 0; i < MapWorlds.Length; i++)
        {
            Sprite landmark = mapArt.landmarks[i];
            GameObject building = SpriteChild(landmark.name, worlds, landmark, Color.white, 0, LandmarkPosition(i), Vector2.one);
            castles[i] = building.transform;
            var footprint = building.AddComponent<BoxCollider2D>();
            footprint.size = new Vector2(landmark.bounds.size.x * 0.75f, 0.24f);
            footprint.offset = new Vector2(0f, 0.14f);
        }

        // Each level's spot: World 1's and the bosses' in front of their castles, and the smaller yellow ones on the way.
        WorldNode keep = null;
        for (int i = 0; i < Mathf.Min(levelCount, worldData.worlds.Count); i++)
        {
            (_, _, int territory, int level) = levels[i];
            GameObject node = Spawn(prefabs.worldNode, worlds, LevelSpot(territory, level), $"{worldData.worlds[i].displayName} Node");
            var worldNode = node.GetComponent<WorldNode>();
            SetFields(worldNode, ("worldIndex", i));
            if (i == 0)
                keep = worldNode;
            if (level < 2)
            {
                node.transform.localScale = Vector3.one * 0.7f;
                PrefabUtility.RecordPrefabInstancePropertyModifications(node.transform);
                SetFields(worldNode,
                    ("openColor", new Color(0.95f, 0.8f, 0.3f)),
                    ("clearedColor", new Color(0.62f, 0.52f, 0.32f)),
                    ("lockedColor", new Color(0.38f, 0.35f, 0.32f)));
            }

            // Preview the name and color in the editor. WorldNode does the same at runtime,
            // so progress and later edits to WorldMapData show up in game.
            worldNode.ApplyWorld(worldData.worlds[i]);
            PrefabUtility.RecordPrefabInstancePropertyModifications(node.transform.Find("Body").GetComponent<SpriteRenderer>());
            PrefabUtility.RecordPrefabInstancePropertyModifications(node.transform.Find("Glow").GetComponent<SpriteRenderer>());
            PrefabUtility.RecordPrefabInstancePropertyModifications(node.transform.Find("Label/Plate/Text").GetComponent<Text>());
        }

        Transform decor = new GameObject("Decor").transform;
        decor.SetParent(map);
        ScatterDecor(decor, mapArt);

        GameObject player = Spawn(prefabs.mapPlayer, null, MapPlayerStart);

        // The camera follows the player but never shows past the map's edges.
        var follow = camera.gameObject.AddComponent<CameraFollow>();
        // Once every level is cleared: the finale's shot of the island, the castles and the keep (see FinaleIntro).
        SetFields(new GameObject("FinaleIntro").AddComponent<FinaleIntro>(),
            ("worldData", worldData), ("mapCamera", camera), ("pixelPerfect", camera.GetComponent<PixelPerfectCamera>()), ("follow", follow),
            ("islandSize", (Vector2)mapArt.island.bounds.size), ("castles", castles.Skip(1).Append(castles[0]).ToArray()), ("keep", keep));
        SetFields(follow,
            ("target", player.transform),
            ("smoothTime", 0.2f),
            ("offset", Vector2.zero),
            ("lookAheadDistance", 0f),
            ("boundsMin", new Vector2(-MapWidth, -MapHeight) * 0.5f / RetroPixelsPerUnit),
            ("boundsMax", new Vector2(MapWidth, MapHeight) * 0.5f / RetroPixelsPerUnit));

        // The world popup, hidden until a node is selected.
        Canvas canvas = CreateScreenCanvas("PopupCanvas", 20);
        RectTransform popupRoot = CreateUIObject("WorldPopup", canvas.transform);
        Stretch(popupRoot);
        popupRoot.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.55f); // dims the map and blocks clicks

        RectTransform panel = CreatePanel("Panel", popupRoot, Vector2.zero, new Vector2(800f, 400f));

        Text title = CreateText(panel, "Title", "World", TextLarge, Parchment);
        AddPixelShadow(title);
        Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(700f, 60f));

        Text message = CreateText(panel, "Message", "", TextNormal, Parchment);
        message.horizontalOverflow = HorizontalWrapMode.Wrap;
        AddPixelShadow(message);
        Place(message.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 15f), new Vector2(720f, 100f));

        // Side by side, each with room on its left for the sword cursor.
        Button enter = CreateMenuItem(panel, "Enter", TextLarge, new Vector2(180f, 60f), out Text enterLabel);
        Place((RectTransform)enter.transform, new Vector2(0.5f, 0f), new Vector2(-110f, 75f), new Vector2(180f, 60f));
        Button close = CreateMenuItem(panel, "Close", TextLarge, new Vector2(180f, 60f), out _);
        Place((RectTransform)close.transform, new Vector2(0.5f, 0f), new Vector2(210f, 75f), new Vector2(180f, 60f));

        var popup = popupRoot.gameObject.AddComponent<WorldPopup>();
        SetFields(popup,
            ("titleText", title),
            ("messageText", message),
            ("enterButton", enter),
            ("enterLabel", enterLabel),
            ("closeButton", close),
            ("disabledLabelColor", Color.white)); // the button's own gray tint already shows it's off
        popupRoot.gameObject.SetActive(false);

        Canvas hud = CreateScreenCanvas("HUD", 10);
        Text hint = CreateText(hud.transform, "Hint", "E / Enter: Select world    Esc: Main Menu", TextSmall, Parchment, TextAnchor.LowerLeft);
        AddPixelShadow(hint);
        Place(hint.rectTransform, Vector2.zero, new Vector2(430f, 40f), new Vector2(800f, 40f));

        var manager = new GameObject("WorldMapManager").AddComponent<WorldMapManager>();
        SetFields(manager,
            ("worldData", worldData),
            ("popup", popup),
            ("backAction", ActionReference("Player/Back")));
        SetFields(manager.gameObject.AddComponent<MapCheats>(), ("worldData", worldData));

        CreateEventSystem(null);
        SaveScene(SceneNames.WorldMap);
    }

    // ------------------------------------------------------------ scene helpers

    static void NewScene() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

    // Music on a loop. Options' volume slider turns it down too (it sets the AudioListener's volume).
    static AudioSource CreateMusic(string name, string path)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        if (clip == null)
        {
            Debug.LogWarning($"ProjectBuilder: no music at {path}; {name} is left out.");
            return null;
        }
        var source = new GameObject(name).AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        return source;
    }

    // The scene's place sounds (see Ambience).
    static void CreateAmbience(SoundBank.Where place) => SetFields(new GameObject("Ambience").AddComponent<Ambience>(), ("place", (int)place));

    // Starts a new, empty scene like NewScene, but moves the old scene's root object with
    // this name into it, so hand-made content survives a rebuild. Returns it, or null.
    static GameObject NewSceneKeeping(string sceneName, string rootName)
    {
        if (!File.Exists(ScenePath(sceneName)))
        {
            NewScene();
            return null;
        }

        Scene old = EditorSceneManager.OpenScene(ScenePath(sceneName), OpenSceneMode.Single);
        Scene fresh = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        GameObject kept = old.GetRootGameObjects().FirstOrDefault(root => root.name == rootName);
        if (kept != null)
            SceneManager.MoveGameObjectToScene(kept, fresh);
        SceneManager.SetActiveScene(fresh);
        EditorSceneManager.CloseScene(old, true);
        return kept;
    }

    static string ScenePath(string sceneName) => $"{ScenesFolder}/{sceneName}.unity";

    static void SaveScene(string sceneName)
    {
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), ScenePath(sceneName));
    }

    static Camera CreateCamera(Color background)
    {
        var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);

        var camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true;
        // Same size the Pixel Perfect Camera picks at 1080p, so the first frame matches.
        camera.orthographicSize = ReferenceHeight * 0.5f / PixelsPerUnit;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = background;
        camera.GetUniversalAdditionalCameraData();

        cameraObject.AddComponent<AudioListener>();
        return camera;
    }

    // refWidth x refHeight is how much of the scene it shows, in pixels at 100 per unit. Pick
    // a size 1080p divides evenly (960x540 is 2x, 640x360 3x), or it shows more than that.
    static void AddPixelPerfectCamera(Camera camera, int refWidth = ReferenceWidth, int refHeight = ReferenceHeight)
    {
        var pixelPerfect = camera.gameObject.AddComponent<PixelPerfectCamera>();
        pixelPerfect.assetsPPU = PixelsPerUnit;
        pixelPerfect.refResolutionX = refWidth;
        pixelPerfect.refResolutionY = refHeight;
        camera.orthographicSize = refHeight * 0.5f / PixelsPerUnit; // what it shows at 1080p, so the first frame matches
        pixelPerfect.gridSnapping = PixelPerfectCamera.GridSnapping.PixelSnapping; // keeps pixel art crisp while scrolling
    }

    // The URP 2D renderer lights sprites; one global light shows them at full brightness.
    static void CreateGlobalLight()
    {
        var light = new GameObject("Global Light 2D").AddComponent<Light2D>();
        light.lightType = Light2D.LightType.Global;
        light.color = Color.white;
        light.intensity = 1f;
    }

    static void CreateEventSystem(GameObject firstSelected)
    {
        var eventSystemObject = new GameObject("EventSystem");
        eventSystemObject.AddComponent<EventSystem>().firstSelectedGameObject = firstSelected;
        eventSystemObject.AddComponent<InputSystemUIInputModule>(); // uses the Input System's default UI actions
        eventSystemObject.AddComponent<KeepSelection>();
    }

    static GameObject Spawn(GameObject prefab, Transform parent, Vector2 position, string name = null)
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        instance.transform.position = position;
        if (name != null)
            instance.name = name;

        // Direct edits to prefab instances must be recorded or they may not be saved.
        PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
        PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
        return instance;
    }

    // Places a platform prefab by its left edge, right edge, top surface and thickness.
    // The grass blades reach GroundBladeHeight above the top.
    static GameObject Platform(Prefabs prefabs, Transform parent, float left, float right, float top, float thickness)
    {
        GameObject platform = Spawn(prefabs.platform, parent, new Vector2((left + right) * 0.5f, top - (thickness - GroundBladeHeight) * 0.5f));

        var renderer = platform.GetComponent<SpriteRenderer>();
        renderer.size = new Vector2(right - left, thickness + GroundBladeHeight);
        var collider = platform.GetComponent<BoxCollider2D>();
        collider.size = new Vector2(right - left, thickness);

        PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
        return platform;
    }

    static void Wall(Transform parent, string name, Vector2 position, Vector2 size)
    {
        var wall = new GameObject(name, typeof(BoxCollider2D));
        wall.transform.SetParent(parent);
        wall.transform.position = position;
        wall.GetComponent<BoxCollider2D>().size = size;
    }

    static GameObject SpriteChild(string name, Transform parent, Sprite sprite, Color color, int sortingOrder, Vector2 localPosition, Vector2 scale)
    {
        var child = new GameObject(name);
        child.transform.SetParent(parent, false);
        child.transform.localPosition = localPosition;
        child.transform.localScale = new Vector3(scale.x, scale.y, 1f);

        var renderer = child.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = color;
        renderer.sortingOrder = sortingOrder;
        return child;
    }

    // ---------------------------------------------------------------- UI helpers

    static Canvas CreateScreenCanvas(string name, int sortingOrder)
    {
        var canvasObject = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;

        // Lay the UI out for 1920x1080 and scale it to any window size.
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        return canvas;
    }

    static RectTransform CreateUIObject(string name, Transform parent)
    {
        var uiObject = new GameObject(name, typeof(RectTransform));
        uiObject.transform.SetParent(parent, false);
        return (RectTransform)uiObject.transform;
    }

    // A dark panel with the logo's black-and-parchment pixel border.
    static RectTransform CreatePanel(string name, Transform parent, Vector2 position, Vector2 size)
    {
        RectTransform panel = CreateUIObject(name, parent);
        Place(panel, new Vector2(0.5f, 0.5f), position, size);
        var image = panel.gameObject.AddComponent<Image>();
        image.sprite = ui.frame;
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = UIPixelMultiplier;
        return panel;
    }

    // Text in the pixel font. Use TextSmall/Normal/Large/Huge so the pixels stay square.
    static Text CreateText(Transform parent, string name, string content, int fontSize, Color color,
                           TextAnchor alignment = TextAnchor.MiddleCenter)
    {
        var text = CreateUIObject(name, parent).gameObject.AddComponent<Text>();
        text.font = ui.font;
        text.text = content;
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = alignment;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }

    // A one-pixel drop shadow, the classic way to keep pixel text readable on anything.
    static void AddPixelShadow(Text text)
    {
        float pixel = text.fontSize / 7f;
        var shadow = text.gameObject.AddComponent<Shadow>();
        shadow.effectColor = Palette['k'];
        shadow.effectDistance = new Vector2(pixel, -pixel);
    }

    // A retro menu item: plain text that turns gold while selected (by mouse, keys or
    // gamepad), with the little sword cursor appearing on its left.
    static Button CreateMenuItem(Transform parent, string label, int fontSize, Vector2 size, out Text labelText)
    {
        RectTransform rect = CreateUIObject(label + "Button", parent);
        rect.sizeDelta = size;
        var layout = rect.gameObject.AddComponent<LayoutElement>();
        layout.preferredWidth = size.x;
        layout.preferredHeight = size.y;

        labelText = CreateText(rect, "Label", label, fontSize, Color.white, TextAnchor.MiddleLeft);
        Stretch(labelText.rectTransform);
        labelText.raycastTarget = true; // the text is what the mouse clicks
        AddPixelShadow(labelText);

        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = labelText;
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = Parchment;
        colors.highlightedColor = Gold;
        colors.selectedColor = Gold;
        colors.pressedColor = Color.white;
        colors.disabledColor = DisabledGray;
        colors.fadeDuration = 0f; // snap between colors, like an old console menu
        button.colors = colors;
        rect.gameObject.AddComponent<SelectOnHover>();

        // The cursor's right edge sits two font pixels left of the text.
        float pixel = fontSize / 7f;
        RectTransform cursor = CreateUIObject("Cursor", rect);
        var cursorImage = cursor.gameObject.AddComponent<Image>();
        cursorImage.sprite = ui.cursor;
        cursorImage.raycastTarget = false;
        cursor.anchorMin = cursor.anchorMax = new Vector2(0f, 0.5f);
        cursor.pivot = new Vector2(1f, 0.5f);
        cursor.sizeDelta = ui.cursor.rect.size * pixel;
        cursor.anchoredPosition = new Vector2(-2f * pixel, 0f);
        cursor.gameObject.SetActive(false);
        SetFields(rect.gameObject.AddComponent<SelectionCursor>(), ("cursor", cursor.gameObject));

        return button;
    }

    // A pixel-art slider: dark track, gold fill, and a knob that turns gold when selected.
    static Slider CreateSlider(Transform parent)
    {
        var resources = new DefaultControls.Resources
        {
            standard = ui.sliderFill,
            background = ui.sliderTrack,
            knob = ui.sliderKnob,
        };

        GameObject sliderObject = DefaultControls.CreateSlider(resources);
        sliderObject.name = "VolumeSlider";
        sliderObject.transform.SetParent(parent, false);
        sliderObject.AddComponent<SelectOnHover>();

        foreach (Image image in sliderObject.GetComponentsInChildren<Image>())
        {
            image.color = Color.white;
            image.pixelsPerUnitMultiplier = UIPixelMultiplier;
        }

        var slider = sliderObject.GetComponent<Slider>();
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.value = 1f;
        slider.handleRect.sizeDelta = new Vector2(ui.sliderKnob.rect.width * 4f, 0f);
        slider.handleRect.GetComponent<Image>().preserveAspect = true;

        ColorBlock colors = slider.colors;
        colors.normalColor = Parchment;
        colors.highlightedColor = Gold;
        colors.selectedColor = Gold;
        colors.pressedColor = Color.white;
        colors.fadeDuration = 0f;
        slider.colors = colors;
        return slider;
    }

    // A name sign in the world (not on screen), used for the world names on the map:
    // pixel text on a small framed plate that grows to fit the name. At this scale one
    // font pixel is exactly one map pixel.
    static Text CreateWorldLabel(Transform parent, Vector2 localPosition)
    {
        var canvasObject = new GameObject("Label", typeof(RectTransform), typeof(Canvas));
        canvasObject.transform.SetParent(parent, false);

        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 50; // above trees and the player, so names are always readable

        var rect = (RectTransform)canvasObject.transform;
        rect.sizeDelta = new Vector2(600f, 120f);
        rect.localPosition = localPosition;
        rect.localScale = Vector3.one * 0.005f;

        RectTransform plate = CreateUIObject("Plate", rect);
        Place(plate, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        var plateImage = plate.gameObject.AddComponent<Image>();
        plateImage.sprite = ui.frame;
        plateImage.type = Image.Type.Sliced;
        plateImage.pixelsPerUnitMultiplier = UIPixelMultiplier;
        plateImage.raycastTarget = false;

        // The plate sizes itself around the text.
        var layout = plate.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(24, 24, 16, 16); // clears the 3-pixel frame
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        var fitter = plate.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        Text text = CreateText(plate, "Text", "World", TextNormal, Parchment);
        AddPixelShadow(text);
        // The font reports less height than one line needs, so give it a full line (10 font pixels).
        text.gameObject.AddComponent<LayoutElement>().preferredHeight = TextNormal * 10f / 7f;
        return text;
    }

    static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
    {
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    // ---------------------------------------------------------- build settings

    static void UpdateBuildSettings()
    {
        string[] ourScenes = new[] { SceneNames.MainMenu, SceneNames.Level00, SceneNames.Level01, SceneNames.WorldMap }
            .Concat(PlaceholderLevels).Append(SceneNames.Reckoning).Append(SceneNames.Credits).Select(ScenePath).ToArray();

        // Ours first, in order; any other scenes already listed stay after them.
        var scenes = ourScenes.Select(path => new EditorBuildSettingsScene(path, true)).ToList();
        scenes.AddRange(EditorBuildSettings.scenes.Where(s => !ourScenes.Contains(s.path) && File.Exists(s.path)));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    // ---------------------------------------------------------- serialized fields

    // Sets private [SerializeField] fields by name, the same way the Inspector does.
    // A typo in a field name throws, so the build fails loudly instead of leaving a missing reference.
    static void SetFields(Object target, params (string name, object value)[] fields)
    {
        var serialized = new SerializedObject(target);
        foreach ((string name, object value) in fields)
        {
            SerializedProperty property = serialized.FindProperty(name)
                ?? throw new System.ArgumentException($"{target.GetType().Name} has no serialized field '{name}'.");

            switch (value)
            {
                case Object reference: property.objectReferenceValue = reference; break;
                case Object[] references: // e.g. animation frames
                    property.arraySize = references.Length;
                    for (int i = 0; i < references.Length; i++)
                        property.GetArrayElementAtIndex(i).objectReferenceValue = references[i];
                    break;
                case Color[] colors:
                    property.arraySize = colors.Length;
                    for (int i = 0; i < colors.Length; i++)
                        property.GetArrayElementAtIndex(i).colorValue = colors[i];
                    break;
                case string[] texts:
                    property.arraySize = texts.Length;
                    for (int i = 0; i < texts.Length; i++)
                        property.GetArrayElementAtIndex(i).stringValue = texts[i];
                    break;
                case int number: property.intValue = number; break; // also LayerMask fields
                case float number: property.floatValue = number; break;
                case bool flag: property.boolValue = flag; break;
                case string text: property.stringValue = text; break;
                case Color color: property.colorValue = color; break;
                case Vector2 vector: property.vector2Value = vector; break;
                default: throw new System.ArgumentException($"Unsupported value for '{name}': {value}");
            }
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }
}
