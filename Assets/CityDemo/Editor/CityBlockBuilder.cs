using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace CityDemo.EditorTools
{
    /// <summary>
    /// Adds a "City Demo" menu to the Unity editor that builds a simple city block out of
    /// boxes (streets, sidewalks, buildings, street lights, trees, parked cars) and drops in
    /// the Starter Assets third-person character.
    ///
    /// Layout, seen from above. The main street runs north-south along Z, and a short cross
    /// street runs east-west along X. They meet at the origin.
    /// </summary>
    public static class CityBlockBuilder
    {
        // ---------- Layout (metres) ----------
        private const float HalfLength = 100f;   // main street runs from z = -100 to +100
        private const float CrossHalf = 60f;     // cross street runs from x = -60 to +60
        private const float RoadHalf = 6f;       // roads are 12 m wide
        private const float SidewalkWidth = 4f;
        private const float CurbHeight = 0.15f;  // low enough for the character to step up
        private const float FloorHeight = 3.5f;
        private const float MaxMainDepth = 20f;  // depth of buildings on the main street
        private const int DefaultSeed = 2026;

        private const string RootName = "CityBlock";
        private const string SpawnName = "PlayerSpawn";
        private const string HudName = "DemoHUD";
        private const string MaterialFolder = "Assets/CityDemo/Materials";
        public const string ScenePath = "Assets/Scenes/CityBlock.unity";
        private const string MenuRoot = "City Demo/";

        private static readonly Dictionary<string, Material> MaterialCache = new Dictionary<string, Material>();

        // =====================================================================
        // Menu items
        // =====================================================================

        [MenuItem(MenuRoot + "Build Demo Scene (one click)", priority = 0)]
        public static void BuildDemoScene()
        {
            if (File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("City Demo",
                    ScenePath + " already exists. Replace it with a freshly built scene?", "Replace", "Cancel"))
            {
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            string playerReport = BuildDemoSceneUnattended();

            EditorUtility.DisplayDialog("City Demo",
                "Built and saved " + ScenePath + ".\n\n" + playerReport +
                "\n\nPress the Play button (top centre) to walk around.", "OK");
        }

        /// <summary>
        /// Builds and saves the demo scene without any dialogs, replacing an existing one.
        /// Used by the menu item above and by tools/setup-windows.ps1 (via CityDemoAutomation).
        /// Returns the player report.
        /// </summary>
        public static string BuildDemoSceneUnattended()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            BuildCity(DefaultSeed);
            string playerReport = AddPlayer(false);

            EnsureFolder("Assets/Scenes");
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                throw new IOException("Couldn't save " + ScenePath);
            }
            AddSceneToBuildSettings(ScenePath);
            return playerReport;
        }

        [MenuItem(MenuRoot + "1. Build City Block (in current scene)", priority = 20)]
        public static void BuildCityMenu()
        {
            BuildCity(DefaultSeed);
        }

        [MenuItem(MenuRoot + "1b. Build City Block (random layout)", priority = 21)]
        public static void BuildCityRandomMenu()
        {
            BuildCity(Environment.TickCount);
        }

        [MenuItem(MenuRoot + "2. Add Player (Starter Assets)", priority = 22)]
        public static void AddPlayerMenu()
        {
            EditorUtility.DisplayDialog("City Demo", AddPlayer(true), "OK");
        }

        [MenuItem(MenuRoot + "3. Move Player To Spawn", priority = 23)]
        public static void MovePlayerToSpawnMenu()
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            Transform spawn = FindSpawn();
            if (player == null || spawn == null)
            {
                EditorUtility.DisplayDialog("City Demo",
                    "Need both a player (an object tagged 'Player') and a PlayerSpawn in the scene. " +
                    "Run 'Build City Block' and 'Add Player' first.", "OK");
                return;
            }

            Undo.RecordObject(player.transform, "Move Player To Spawn");
            player.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
            EditorSceneManager.MarkSceneDirty(player.scene);
        }

        // =====================================================================
        // City
        // =====================================================================

        public static GameObject BuildCity(int seed)
        {
            MaterialCache.Clear();
            Random rng = new Random(seed);

            // Remove the previous build (undoable).
            GameObject old = GameObject.Find(RootName);
            if (old != null) Undo.DestroyObjectImmediate(old);
            GameObject oldSpawn = GameObject.Find(SpawnName);
            if (oldSpawn != null) Undo.DestroyObjectImmediate(oldSpawn);
            GameObject oldHud = GameObject.Find(HudName);
            if (oldHud != null) Undo.DestroyObjectImmediate(oldHud);

            GameObject root = new GameObject(RootName);
            Transform roads = Group("Roads", root.transform);
            Transform markings = Group("RoadMarkings", root.transform);
            Transform sidewalks = Group("Sidewalks", root.transform);
            Transform buildings = Group("Buildings", root.transform);
            Transform props = Group("Props", root.transform);
            Transform bounds = Group("Boundaries", root.transform);

            BuildRoads(roads);
            BuildMarkings(markings);
            BuildSidewalks(sidewalks);
            BuildBuildings(buildings, rng);
            BuildStreetLightsAndTrees(props);
            BuildParkedCars(props, rng);
            BuildBoundaries(bounds);

            MarkStatic(root);
            EnsureSun();

            // Spawn point: east sidewalk, south of the intersection, facing up the street.
            GameObject spawn = new GameObject(SpawnName);
            spawn.transform.position = new Vector3(RoadHalf + SidewalkWidth * 0.5f, CurbHeight + 0.05f, -35f);
            spawn.transform.rotation = Quaternion.LookRotation(Vector3.forward);
            spawn.AddComponent<PlayerSafetyNet>();

            GameObject hud = new GameObject(HudName);
            hud.AddComponent<GamepadStatusHUD>();

            Undo.RegisterCreatedObjectUndo(root, "Build City Block");
            Undo.RegisterCreatedObjectUndo(spawn, "Build City Block");
            Undo.RegisterCreatedObjectUndo(hud, "Build City Block");
            EditorSceneManager.MarkSceneDirty(root.scene);
            AssetDatabase.SaveAssets();

            Selection.activeGameObject = spawn;
            return root;
        }

        private static void BuildRoads(Transform parent)
        {
            Material asphalt = Mat("Asphalt", new Color(0.18f, 0.18f, 0.2f), 0.15f);
            // One big asphalt slab under everything; its top surface sits at y = 0.
            Box("Asphalt", parent, new Vector3(0f, -0.25f, 0f),
                new Vector3(CrossHalf * 2f, 0.5f, HalfLength * 2f), asphalt);
        }

        private static void BuildMarkings(Transform parent)
        {
            Material yellow = Mat("LineYellow", new Color(0.95f, 0.75f, 0.1f), 0.3f);
            Material white = Mat("LineWhite", new Color(0.92f, 0.92f, 0.92f), 0.3f);
            const float y = 0.006f;
            const float t = 0.01f;
            float start = RoadHalf + 3.5f; // keep markings out of the intersection and crosswalks

            foreach (int dir in new[] { -1, 1 })
            {
                // Main street: double yellow centre line.
                float mainLen = HalfLength - start;
                float mainMid = dir * (start + mainLen * 0.5f);
                Box("CentreLine", parent, new Vector3(-0.12f, y, mainMid), new Vector3(0.12f, t, mainLen), yellow, false);
                Box("CentreLine", parent, new Vector3(0.12f, y, mainMid), new Vector3(0.12f, t, mainLen), yellow, false);

                // Cross street: double yellow centre line.
                float crossLen = CrossHalf - start;
                float crossMid = dir * (start + crossLen * 0.5f);
                Box("CentreLine", parent, new Vector3(crossMid, y, -0.12f), new Vector3(crossLen, t, 0.12f), yellow, false);
                Box("CentreLine", parent, new Vector3(crossMid, y, 0.12f), new Vector3(crossLen, t, 0.12f), yellow, false);

                // Dashed white lane dividers on the main street.
                for (float z = start + 1.5f; z < HalfLength - 1.5f; z += 9f)
                {
                    Box("LaneDash", parent, new Vector3(-3f, y, dir * z), new Vector3(0.12f, t, 3f), white, false);
                    Box("LaneDash", parent, new Vector3(3f, y, dir * z), new Vector3(0.12f, t, 3f), white, false);
                }

                // Crosswalks: across the main street (north and south of the intersection) ...
                float cwMain = dir * (RoadHalf + 1.5f);
                for (float x = -RoadHalf + 0.6f; x <= RoadHalf - 0.5f; x += 1.1f)
                {
                    Box("Crosswalk", parent, new Vector3(x, y, cwMain), new Vector3(0.55f, t, 3f), white, false);
                }
                // ... and across the cross street (east and west of the intersection).
                float cwCross = dir * (RoadHalf + 1.5f);
                for (float z = -RoadHalf + 0.6f; z <= RoadHalf - 0.5f; z += 1.1f)
                {
                    Box("Crosswalk", parent, new Vector3(cwCross, y, z), new Vector3(3f, t, 0.55f), white, false);
                }
            }
        }

        private static void BuildSidewalks(Transform parent)
        {
            Material concrete = Mat("Sidewalk", new Color(0.62f, 0.62f, 0.6f), 0.1f);
            Material curb = Mat("Curb", new Color(0.5f, 0.5f, 0.48f), 0.1f);

            // Each of the four corners between the roads is one raised slab.
            foreach (int sx in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })
            {
                float w = CrossHalf - RoadHalf;
                float d = HalfLength - RoadHalf;
                Vector3 centre = new Vector3(sx * (RoadHalf + w * 0.5f), CurbHeight * 0.5f, sz * (RoadHalf + d * 0.5f));
                Box("SidewalkSlab", parent, centre, new Vector3(w, CurbHeight, d), concrete);

                // Slightly darker curb strips along both road edges (just for looks).
                Box("Curb", parent, new Vector3(sx * (RoadHalf + 0.15f), CurbHeight + 0.003f, sz * (RoadHalf + d * 0.5f)),
                    new Vector3(0.3f, 0.006f, d), curb, false);
                Box("Curb", parent, new Vector3(sx * (RoadHalf + w * 0.5f), CurbHeight + 0.003f, sz * (RoadHalf + 0.15f)),
                    new Vector3(w, 0.006f, 0.3f), curb, false);
            }
        }

        private static void BuildBuildings(Transform parent, Random rng)
        {
            float frontage = RoadHalf + SidewalkWidth; // building faces start here

            foreach (int sx in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })
            {
                // Along the main street, facing the road (towards -sx on X).
                float z = frontage;
                while (z < HalfLength - 6f)
                {
                    float width = Mathf.Min(Range(rng, 10f, 18f), HalfLength - 2f - z);
                    if (width < 6f) break;
                    float depth = Range(rng, 12f, MaxMainDepth);
                    Vector3 centre = new Vector3(sx * (frontage + depth * 0.5f), CurbHeight, sz * (z + width * 0.5f));
                    MakeBuilding(parent, centre, width, depth, Range(rng, 9f, 42f), new Vector3(-sx, 0f, 0f), rng);
                    z += width + (rng.NextDouble() < 0.3 ? 2.5f : 0.4f); // the odd alley
                }

                // Along the cross street, facing the road (towards -sz on Z).
                float x = frontage + MaxMainDepth + 2f;
                while (x < CrossHalf - 6f)
                {
                    float width = Mathf.Min(Range(rng, 10f, 16f), CrossHalf - 2f - x);
                    if (width < 6f) break;
                    float depth = Range(rng, 12f, 20f);
                    Vector3 centre = new Vector3(sx * (x + width * 0.5f), CurbHeight, sz * (frontage + depth * 0.5f));
                    MakeBuilding(parent, centre, width, depth, Range(rng, 9f, 36f), new Vector3(0f, 0f, -sz), rng);
                    x += width + 0.4f;
                }
            }
        }

        /// <summary>
        /// Creates one building. <paramref name="basePos"/> is the centre of its footprint at
        /// ground level; <paramref name="facing"/> points from the building towards the street.
        /// Width runs along the street, depth runs away from it.
        /// </summary>
        private static void MakeBuilding(Transform parent, Vector3 basePos, float width, float depth, float height,
                                         Vector3 facing, Random rng)
        {
            Color[] wallColours =
            {
                new Color(0.72f, 0.45f, 0.35f), // brick
                new Color(0.55f, 0.3f, 0.25f),  // dark brick
                new Color(0.8f, 0.76f, 0.66f),  // sandstone
                new Color(0.6f, 0.62f, 0.65f),  // concrete
                new Color(0.42f, 0.46f, 0.52f), // slate
                new Color(0.85f, 0.82f, 0.78f), // cream
                new Color(0.35f, 0.4f, 0.38f),  // green-grey
            };
            Color[] awningColours =
            {
                new Color(0.7f, 0.12f, 0.12f), new Color(0.1f, 0.35f, 0.2f),
                new Color(0.12f, 0.2f, 0.5f), new Color(0.15f, 0.15f, 0.15f),
            };

            int wallIndex = rng.Next(wallColours.Length);
            Material wall = Mat("Wall" + wallIndex, wallColours[wallIndex], 0.1f);
            Material glass = Mat("Glass", new Color(0.12f, 0.18f, 0.26f), 0.9f);
            Material shopGlass = Mat("ShopGlass", new Color(0.25f, 0.32f, 0.38f), 0.9f);
            Material roof = Mat("Roof", new Color(0.3f, 0.3f, 0.3f), 0.05f);
            int awningIndex = rng.Next(awningColours.Length);
            Material awning = Mat("Awning" + awningIndex, awningColours[awningIndex], 0.2f);

            height = Mathf.Max(FloorHeight * 2f, Mathf.Round(height / FloorHeight) * FloorHeight);

            // Local space: +Z faces the street, X runs along it.
            GameObject building = new GameObject("Building");
            building.transform.SetParent(parent, false);
            building.transform.position = basePos;
            building.transform.rotation = Quaternion.LookRotation(facing);
            Transform b = building.transform;

            float front = depth * 0.5f;
            Box("Body", b, new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, depth), wall);
            Box("RoofLedge", b, new Vector3(0f, height + 0.15f, 0f), new Vector3(width + 0.4f, 0.3f, depth + 0.4f), roof, false);

            // Ground floor shopfront and awning.
            Box("Shopfront", b, new Vector3(0f, 1.5f, front + 0.03f), new Vector3(width - 1.6f, 2.4f, 0.08f), shopGlass, false);
            Box("Awning", b, new Vector3(0f, 3.0f, front + 0.6f), new Vector3(width - 1.2f, 0.12f, 1.2f), awning, false);

            // One band of windows per upper floor.
            int floors = Mathf.RoundToInt(height / FloorHeight);
            for (int f = 1; f < floors; f++)
            {
                float y = f * FloorHeight + FloorHeight * 0.5f;
                Box("Windows", b, new Vector3(0f, y, front + 0.03f), new Vector3(width - 2f, 1.6f, 0.08f), glass, false);
            }
        }

        private static void BuildStreetLightsAndTrees(Transform parent)
        {
            Material metal = Mat("LampPost", new Color(0.15f, 0.16f, 0.17f), 0.5f);
            Material lamp = Mat("LampGlow", new Color(1f, 0.92f, 0.7f), 0.5f, new Color(1f, 0.85f, 0.55f) * 2f);
            Material bark = Mat("Bark", new Color(0.3f, 0.2f, 0.12f), 0.05f);
            Material leaves = Mat("Leaves", new Color(0.22f, 0.45f, 0.18f), 0.05f);

            float curbX = RoadHalf + 0.6f; // just inside the sidewalk edge
            foreach (int sx in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })
            {
                for (float z = RoadHalf + 10f; z < HalfLength - 4f; z += 25f)
                {
                    // Street light: pole, arm reaching over the road, glowing lamp head.
                    Vector3 basePos = new Vector3(sx * curbX, CurbHeight, sz * z);
                    Cylinder("LampPost", parent, basePos + new Vector3(0f, 3f, 0f), new Vector3(0.18f, 3f, 0.18f), metal, true);
                    Box("LampArm", parent, basePos + new Vector3(-sx * 0.9f, 5.9f, 0f), new Vector3(1.8f, 0.1f, 0.1f), metal, false);
                    Box("LampHead", parent, basePos + new Vector3(-sx * 1.7f, 5.8f, 0f), new Vector3(0.6f, 0.15f, 0.35f), lamp, false);

                    // Tree halfway between lights.
                    Vector3 treePos = new Vector3(sx * (curbX + 0.4f), CurbHeight, sz * (z + 12.5f));
                    if (Mathf.Abs(treePos.z) < HalfLength - 4f)
                    {
                        Cylinder("TreeTrunk", parent, treePos + new Vector3(0f, 1.5f, 0f), new Vector3(0.3f, 1.5f, 0.3f), bark, true);
                        Sphere("TreeTop", parent, treePos + new Vector3(0f, 4.2f, 0f), new Vector3(3f, 2.8f, 3f), leaves, false);
                    }
                }
            }
        }

        private static void BuildParkedCars(Transform parent, Random rng)
        {
            Color[] paint =
            {
                new Color(0.75f, 0.1f, 0.1f), new Color(0.1f, 0.2f, 0.55f), new Color(0.9f, 0.9f, 0.9f),
                new Color(0.08f, 0.08f, 0.08f), new Color(0.55f, 0.55f, 0.58f), new Color(0.9f, 0.7f, 0.1f),
            };
            Material tyre = Mat("Tyre", new Color(0.05f, 0.05f, 0.05f), 0.2f);
            Material carGlass = Mat("CarGlass", new Color(0.1f, 0.12f, 0.15f), 0.95f);

            foreach (int sx in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })
            {
                for (float z = RoadHalf + 14f; z < HalfLength - 8f; z += 6.5f)
                {
                    if (rng.NextDouble() > 0.35) continue; // leave most spaces empty
                    int c = rng.Next(paint.Length);
                    Material body = Mat("CarPaint" + c, paint[c], 0.7f);

                    // Cars park on the right-hand side of the road, facing the way traffic flows.
                    Vector3 pos = new Vector3(sx * (RoadHalf - 1.3f), 0f, sz * z);
                    Vector3 heading = sx > 0 ? Vector3.forward : Vector3.back;
                    MakeCar(parent, pos, heading, body, carGlass, tyre);
                }
            }
        }

        private static void MakeCar(Transform parent, Vector3 pos, Vector3 heading, Material body, Material glass, Material tyre)
        {
            GameObject car = new GameObject("ParkedCar");
            car.transform.SetParent(parent, false);
            car.transform.position = pos;
            car.transform.rotation = Quaternion.LookRotation(heading);
            Transform c = car.transform;

            Box("Body", c, new Vector3(0f, 0.65f, 0f), new Vector3(1.85f, 0.7f, 4.4f), body);
            Box("Cabin", c, new Vector3(0f, 1.3f, -0.2f), new Vector3(1.65f, 0.6f, 2.3f), glass);
            foreach (float wx in new[] { -0.85f, 0.85f })
            foreach (float wz in new[] { -1.4f, 1.4f })
            {
                GameObject wheel = Cylinder("Wheel", c, Vector3.zero, new Vector3(0.66f, 0.12f, 0.66f), tyre, false);
                wheel.transform.localPosition = new Vector3(wx, 0.33f, wz);
                wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
        }

        private static void BuildBoundaries(Transform parent)
        {
            Material barrier = Mat("Barrier", new Color(0.85f, 0.85f, 0.82f), 0.1f);
            Material stripe = Mat("BarrierStripe", new Color(0.9f, 0.45f, 0.05f), 0.2f);

            // Visible barriers where each road ends.
            foreach (int s in new[] { -1, 1 })
            {
                Box("RoadEndBarrier", parent, new Vector3(0f, 0.5f, s * (HalfLength - 1f)), new Vector3(RoadHalf * 2f, 1f, 0.6f), barrier);
                Box("BarrierStripe", parent, new Vector3(0f, 0.7f, s * (HalfLength - 1.31f)), new Vector3(RoadHalf * 2f, 0.2f, 0.02f), stripe, false);
                Box("RoadEndBarrier", parent, new Vector3(s * (CrossHalf - 1f), 0.5f, 0f), new Vector3(0.6f, 1f, RoadHalf * 2f), barrier);
                Box("BarrierStripe", parent, new Vector3(s * (CrossHalf - 1.31f), 0.7f, 0f), new Vector3(0.02f, 0.2f, RoadHalf * 2f), stripe, false);
            }

            // Invisible walls around the whole map so you can't walk off the edge.
            const float h = 30f;
            InvisibleWall(parent, new Vector3(0f, h * 0.5f, HalfLength + 0.5f), new Vector3(CrossHalf * 2f + 2f, h, 1f));
            InvisibleWall(parent, new Vector3(0f, h * 0.5f, -HalfLength - 0.5f), new Vector3(CrossHalf * 2f + 2f, h, 1f));
            InvisibleWall(parent, new Vector3(CrossHalf + 0.5f, h * 0.5f, 0f), new Vector3(1f, h, HalfLength * 2f + 2f));
            InvisibleWall(parent, new Vector3(-CrossHalf - 0.5f, h * 0.5f, 0f), new Vector3(1f, h, HalfLength * 2f + 2f));
        }

        // =====================================================================
        // Player (Starter Assets)
        // =====================================================================

        /// <summary>Adds the Starter Assets third-person player at the spawn. Returns a message for the user.</summary>
        public static string AddPlayer(bool calledFromMenu)
        {
            Transform spawn = FindSpawn();
            Vector3 spawnPos = spawn != null ? spawn.position : new Vector3(8f, 0.2f, -35f);
            Quaternion spawnRot = spawn != null ? spawn.rotation : Quaternion.identity;

            GameObject existing = GameObject.FindGameObjectWithTag("Player");
            if (existing != null)
            {
                Undo.RecordObject(existing.transform, "Move Player To Spawn");
                existing.transform.SetPositionAndRotation(spawnPos, spawnRot);
                EditorSceneManager.MarkSceneDirty(existing.scene);
                return "A player was already in the scene, so it was moved to the spawn point.";
            }

            // Preferred: the Starter Assets prefab that already bundles player, follow camera and main camera.
            GameObject bundle = FindPrefab("NestedParentArmature_Unpack");
            if (bundle != null)
            {
                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(bundle);
                Undo.RegisterCreatedObjectUndo(instance, "Add Player");
                PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);

                Transform player = FindTaggedChild(instance.transform, "Player");
                if (player != null) player.SetPositionAndRotation(spawnPos, spawnRot);
                SnapCamerasBehind(instance.transform, spawnPos, spawnRot);

                if (instance.GetComponentInChildren<Camera>(true) != null) RemoveOtherMainCameras(instance.transform);
                EditorSceneManager.MarkSceneDirty(instance.scene);
                Selection.activeGameObject = player != null ? player.gameObject : instance;
                return "Added the Starter Assets third-person player.";
            }

            // Fallback: build it from the separate prefabs.
            GameObject armature = FindPrefab("PlayerArmature");
            if (armature != null)
            {
                GameObject player = (GameObject)PrefabUtility.InstantiatePrefab(armature);
                Undo.RegisterCreatedObjectUndo(player, "Add Player");
                player.transform.SetPositionAndRotation(spawnPos, spawnRot);
                Transform cameraRoot = FindChild(player.transform, "PlayerCameraRoot");

                GameObject followPrefab = FindPrefab("PlayerFollowCamera");
                bool followOk = false;
                if (followPrefab != null && cameraRoot != null)
                {
                    GameObject follow = (GameObject)PrefabUtility.InstantiatePrefab(followPrefab);
                    Undo.RegisterCreatedObjectUndo(follow, "Add Player");
                    followOk = TrySetFollowTarget(follow, cameraRoot);
                }

                GameObject mainCamPrefab = FindPrefab("MainCamera", "StarterAssets");
                if (mainCamPrefab != null)
                {
                    GameObject cam = (GameObject)PrefabUtility.InstantiatePrefab(mainCamPrefab);
                    Undo.RegisterCreatedObjectUndo(cam, "Add Player");
                    RemoveOtherMainCameras(cam.transform);
                }
                else
                {
                    EnsureBrainOnMainCamera();
                }

                EditorSceneManager.MarkSceneDirty(player.scene);
                Selection.activeGameObject = player;
                return followOk
                    ? "Added the Starter Assets player and wired up its follow camera."
                    : "Added the Starter Assets player, but couldn't wire up the follow camera automatically. " +
                      "Select PlayerFollowCamera and drag PlayerArmature > PlayerCameraRoot into its Follow / Tracking Target field.";
            }

            return "Couldn't find the Starter Assets character in this project.\n\n" +
                   "Import 'Starter Assets - ThirdPerson' (free, from the Unity Asset Store) via Window > Package Manager > My Assets, " +
                   "then run City Demo > 2. Add Player (Starter Assets)." +
                   (calledFromMenu ? "" : "\n\nThe city itself was built and saved.");
        }

        private static void SnapCamerasBehind(Transform root, Vector3 spawnPos, Quaternion spawnRot)
        {
            // Starts the cameras near the player so the first frame doesn't swoop across the map.
            Vector3 camPos = spawnPos + spawnRot * new Vector3(0f, 2f, -4f);
            foreach (Camera cam in root.GetComponentsInChildren<Camera>(true))
            {
                cam.transform.SetPositionAndRotation(camPos, spawnRot);
            }
            Transform follow = FindChild(root, "PlayerFollowCamera");
            if (follow != null) follow.SetPositionAndRotation(camPos, spawnRot);
        }

        private static bool TrySetFollowTarget(GameObject virtualCamera, Transform target)
        {
            bool assigned = false;
            foreach (Component component in virtualCamera.GetComponents<Component>())
            {
                if (component == null) continue;
                SerializedObject so = new SerializedObject(component);
                // Cinemachine 2.x uses m_Follow; Cinemachine 3.x uses Target.TrackingTarget.
                foreach (string path in new[] { "m_Follow", "Target.TrackingTarget" })
                {
                    SerializedProperty prop = so.FindProperty(path);
                    if (prop != null && prop.propertyType == SerializedPropertyType.ObjectReference)
                    {
                        prop.objectReferenceValue = target;
                        assigned = true;
                    }
                }
                so.ApplyModifiedProperties();
            }
            return assigned;
        }

        private static void EnsureBrainOnMainCamera()
        {
            GameObject cam = GameObject.FindGameObjectWithTag("MainCamera");
            if (cam == null) return;
            Type brain = FindType("Unity.Cinemachine.CinemachineBrain", "Cinemachine.CinemachineBrain");
            if (brain != null && cam.GetComponent(brain) == null) Undo.AddComponent(cam, brain);
        }

        private static void RemoveOtherMainCameras(Transform keep)
        {
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach (Camera cam in root.GetComponentsInChildren<Camera>(true))
                {
                    if (cam.transform.IsChildOf(keep)) continue;
                    if (cam.CompareTag("MainCamera")) Undo.DestroyObjectImmediate(cam.gameObject);
                }
            }
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        private static Transform Group(string name, Transform parent)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static GameObject Box(string name, Transform parent, Vector3 localPos, Vector3 size, Material mat, bool collider = true)
        {
            return Primitive(PrimitiveType.Cube, name, parent, localPos, size, mat, collider);
        }

        private static GameObject Cylinder(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat, bool collider)
        {
            return Primitive(PrimitiveType.Cylinder, name, parent, localPos, scale, mat, collider);
        }

        private static GameObject Sphere(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat, bool collider)
        {
            return Primitive(PrimitiveType.Sphere, name, parent, localPos, scale, mat, collider);
        }

        private static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 localPos,
                                           Vector3 scale, Material mat, bool collider)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        private static void InvisibleWall(Transform parent, Vector3 centre, Vector3 size)
        {
            GameObject wall = new GameObject("InvisibleWall");
            wall.transform.SetParent(parent, false);
            wall.transform.localPosition = centre;
            BoxCollider box = wall.AddComponent<BoxCollider>();
            box.size = size;
        }

        private static void MarkStatic(GameObject root)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
            }
        }

        private static void EnsureSun()
        {
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach (Light light in root.GetComponentsInChildren<Light>(true))
                {
                    if (light.type == LightType.Directional) return;
                }
            }

            GameObject sun = new GameObject("Sun");
            Light l = sun.AddComponent<Light>();
            l.type = LightType.Directional;
            l.intensity = 1.2f;
            l.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            Undo.RegisterCreatedObjectUndo(sun, "Build City Block");
        }

        /// <summary>Gets (or creates and saves) a simple coloured material that works in URP and the built-in pipeline.</summary>
        private static Material Mat(string name, Color colour, float smoothness, Color? emission = null)
        {
            if (MaterialCache.TryGetValue(name, out Material cached)) return cached;

            EnsureFolder(MaterialFolder);
            string path = MaterialFolder + "/" + name + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");

            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (shader != null && mat.shader != shader)
            {
                mat.shader = shader;
            }

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", colour);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", colour);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);

            if (emission.HasValue && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }

            EditorUtility.SetDirty(mat);
            MaterialCache[name] = mat;
            return mat;
        }

        private static float Range(Random rng, float min, float max)
        {
            return min + (float)rng.NextDouble() * (max - min);
        }

        private static Transform FindSpawn()
        {
            GameObject spawn = GameObject.Find(SpawnName);
            return spawn != null ? spawn.transform : null;
        }

        private static GameObject FindPrefab(string exactName, string pathMustContain = null)
        {
            foreach (string guid in AssetDatabase.FindAssets(exactName + " t:Prefab"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) != exactName) continue;
                if (pathMustContain != null && path.IndexOf(pathMustContain, StringComparison.OrdinalIgnoreCase) < 0) continue;
                return AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
            return null;
        }

        private static Transform FindTaggedChild(Transform root, string tag)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.CompareTag(tag)) return t;
            }
            return null;
        }

        private static Transform FindChild(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name) return t;
            }
            return null;
        }

        private static Type FindType(params string[] fullNames)
        {
            foreach (System.Reflection.Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                foreach (string name in fullNames)
                {
                    Type type = assembly.GetType(name);
                    if (type != null) return type;
                }
            }
            return null;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static void AddSceneToBuildSettings(string path)
        {
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (EditorBuildSettingsScene s in scenes)
            {
                if (s.path == path) return;
            }
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
